using System.Diagnostics;
using System.Threading.Channels;
using Common.Context;
using Common.Log;

namespace Common.Actor;

/*
 功能：组合式 Actor 核心容器（对标 Kotlin Actor.kt）：
 同一 ActorId 独占 1 个常驻 async Task 主循环（死循环）与单读者 Channel 邮箱，保证状态访问严格串行无锁。
 */
public class Actor<TId, TState>
    where TId : notnull, IActorId
    where TState : class, IActorState
{
    private readonly Channel<ActorEnvelope> _mailboxChannel = Channel.CreateUnbounded<ActorEnvelope>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false,
        AllowSynchronousContinuations = false
    });
    private readonly TaskCompletionSource _completedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<Func<Task>> _closeHooks = new();

    public TId Id { get; }
    public TState? State { get; private set; }
    public bool IsClosing { get; private set; }

    /// <summary>表示当前 Actor 主循环、残留邮箱排空与全部 OnClose 钩子均已彻底完成</summary>
    public Task CompletedTask
    {
        get
        {
            return _completedSource.Task;
        }
    }

    public Actor(TId actorId, TState? initialState)
    {
        Id = actorId;
        State = initialState;
    }

    public bool HasState()
    {
        return State is not null;
    }

    public TState MustState()
    {
        return State ?? throw new InvalidOperationException($"Actor {TId.ActorTypeName}({Id}) 状态尚未初始化");
    }

    public void SetState(TState actorState)
    {
        State = actorState;
    }

    public TState? TakeState()
    {
        var currentState = State;
        State = null;
        return currentState;
    }

    public TState StateOrInsert(Func<TState> stateFactory)
    {
        State ??= stateFactory();
        return State;
    }

    /// <summary>标记当前 Actor 在本条消息处理完毕后退出主循环、排空残留邮箱并触发 OnClose 钩子</summary>
    public void Close()
    {
        IsClosing = true;
    }

    /// <summary>注册 Actor 退出主循环后执行的异步清理钩子</summary>
    public void OnClose(Func<Task> closeHook)
    {
        _closeHooks.Add(closeHook);
    }

    internal bool TryPost(ActorEnvelope actorEnvelope)
    {
        if (IsClosing)
        {
            return false;
        }
        return _mailboxChannel.Writer.TryWrite(actorEnvelope);
    }

    internal void CompleteMailbox()
    {
        _mailboxChannel.Writer.TryComplete();
    }

    /// <summary>启动当前 Actor 的独立常驻异步主循环</summary>
    internal void Start(ActorGroup<TId, TState> actorGroup, ActorEnvelope firstEnvelope)
    {
        _ = Task.Run(() => MainLoopAsync(actorGroup, firstEnvelope));
    }

    private string FormatActorOrigin()
    {
        return $"{NodeContext.ProcessName}.{TId.ActorTypeName}({Id})";
    }

    /// <summary>Actor 常驻串行消费主循环（持续阻塞等待邮箱消息直到 Close() 或邮箱关闭）</summary>
    private async Task MainLoopAsync(ActorGroup<TId, TState> actorGroup, ActorEnvelope firstEnvelope)
    {
        var actorOrigin = FormatActorOrigin();
        var mailboxReader = _mailboxChannel.Reader;

        using var originScope = CallOrigin.ScopeActor(actorOrigin, typeof(ActorGroup<TId, TState>), Id);
        try
        {
            await ProcessEnvelopeAsync(actorGroup, actorOrigin, firstEnvelope);

            while (!IsClosing)
            {
                if (!await mailboxReader.WaitToReadAsync())
                {
                    break;
                }
                while (!IsClosing && mailboxReader.TryRead(out var nextEnvelope))
                {
                    await ProcessEnvelopeAsync(actorGroup, actorOrigin, nextEnvelope);
                }
            }
        }
        catch (Exception exception)
        {
            Serilog.Log.Error(exception, "Actor {Origin} 主循环异常退出", actorOrigin);
        }
        finally
        {
            IsClosing = true;
            _mailboxChannel.Writer.TryComplete();
            DrainRemaining(mailboxReader, actorOrigin);

            // 先执行全部关闭清理钩子，再移出注册表并触发 CompletedTask，确保同 ActorId 不会新旧实例重叠
            foreach (var closeHook in DrainCloseHooks())
            {
                try
                {
                    await closeHook();
                }
                catch (Exception exception)
                {
                    Serilog.Log.Error(exception, "Actor {Origin} 执行 OnClose 钩子失败", actorOrigin);
                }
            }

            actorGroup.RemoveActor(Id, this);
            _completedSource.TrySetResult();
        }
    }

    private async Task ProcessEnvelopeAsync(ActorGroup<TId, TState> actorGroup, string actorOrigin, ActorEnvelope actorEnvelope)
    {
        if (!actorGroup.TryGetHandler(actorEnvelope.AskType, out var registeredHandler))
        {
            actorEnvelope.ReplyCompletionSource?.TrySetException(
                new ActorException(ActorErrorKind.HandlerNotFound, $"未找到处理器: {actorEnvelope.AskName}"));
            return;
        }

        var includeAskBody = actorEnvelope.RpcServicePrefix is null
            || !actorEnvelope.AskName.StartsWith(actorEnvelope.RpcServicePrefix, StringComparison.Ordinal);
        MsgLog.LogActorRecv(actorEnvelope.CallerOrigin, actorOrigin, actorEnvelope.Payload, includeAskBody);

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var answerMessage = await registeredHandler.Handler(this, actorEnvelope.Payload, actorEnvelope.Spawning);
            stopwatch.Stop();
            if (actorEnvelope.ReplyCompletionSource is not null)
            {
                var answerName = answerMessage.GetType().Name;
                var includeAnswerBody = actorEnvelope.RpcServicePrefix is null
                    || !answerName.StartsWith(actorEnvelope.RpcServicePrefix, StringComparison.Ordinal);
                MsgLog.LogActorSend(
                    actorOrigin,
                    actorEnvelope.CallerOrigin,
                    actorEnvelope.AskName,
                    answerMessage,
                    stopwatch.ElapsedMilliseconds,
                    includeAnswerBody);
                actorEnvelope.ReplyCompletionSource.TrySetResult(answerMessage);
            }
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            MsgLog.LogActorError(actorEnvelope.CallerOrigin, actorOrigin, actorEnvelope.AskName, stopwatch.ElapsedMilliseconds, exception.Message);
            if (actorEnvelope.Spawning)
            {
                Close();
            }
            if (actorEnvelope.ReplyCompletionSource is not null)
            {
                actorEnvelope.ReplyCompletionSource.TrySetException(
                    new ActorException(ActorErrorKind.HandlerFailed, exception.Message, exception));
            }
            else
            {
                Serilog.Log.Error(exception, "Actor {Origin} 处理 post {Ask} 失败 (from={From})",
                    actorOrigin, actorEnvelope.AskName, actorEnvelope.CallerOrigin);
            }
        }
    }

    private static void DrainRemaining(ChannelReader<ActorEnvelope> mailboxReader, string actorOrigin)
    {
        while (mailboxReader.TryRead(out var pendingEnvelope))
        {
            pendingEnvelope.ReplyCompletionSource?.TrySetException(
                new ActorException(ActorErrorKind.NotFound, $"Actor 已关闭: {actorOrigin}"));
        }
    }

    private List<Func<Task>> DrainCloseHooks()
    {
        var drainedHooks = new List<Func<Task>>(_closeHooks);
        _closeHooks.Clear();
        return drainedHooks;
    }
}
