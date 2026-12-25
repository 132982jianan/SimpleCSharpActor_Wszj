using System.Collections.Concurrent;
using Common.Context;
using Common.Log;
using Google.Protobuf;

namespace Common.Actor;

/*
 功能：同类 Actor 实例注册表与消息分发器（对标 Kotlin ActorGroup.kt）：
 负责 Actor 实例注册/移除、Ask/Answer 处理器注册校验、自调用死锁检测与广播/优雅停服排空；
 每个 Actor 自身的邮箱与常驻消费主循环完全封装在 Actor<TId, TState> 内部。
 */
public sealed class ActorGroup<TId, TState>
    where TId : notnull, IActorId
    where TState : class, IActorState
{
    internal delegate Task<IMessage> ErasedHandler(Actor<TId, TState> actor, IMessage askMessage, bool spawning);

    internal sealed record RegisteredHandler(bool AllowSpawn, bool AllowRequest, string AskName, ErasedHandler Handler);

    private readonly ConcurrentDictionary<TId, Actor<TId, TState>> _actors = new();
    private readonly ConcurrentDictionary<Type, RegisteredHandler> _handlers = new();
    private readonly object _spawnGate = new();
    private Func<TId, TState?, Actor<TId, TState>> _actorFactory = (actorId, actorState) => new Actor<TId, TState>(actorId, actorState);
    private int _shuttingDown;

    public int ActiveCount
    {
        get
        {
            return _actors.Count;
        }
    }

    public void SetActorFactory(Func<TId, TState?, Actor<TId, TState>> actorFactory)
    {
        _actorFactory = actorFactory;
    }

    internal bool TryGetHandler(Type askType, out RegisteredHandler registeredHandler)
    {
        return _handlers.TryGetValue(askType, out registeredHandler!);
    }

    internal void RemoveActor(TId actorId, Actor<TId, TState> actorInstance)
    {
        _actors.TryRemove(KeyValuePair.Create(actorId, actorInstance));
    }

    private static string AssertProtoNaming<TAsk, TAnswer>()
    {
        var askName = typeof(TAsk).Name;
        var answerName = typeof(TAnswer).Name;
        if (!askName.EndsWith("Ask", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Actor 请求消息类型必须以 Ask 结尾，实际: {askName}");
        }
        if (!answerName.EndsWith("Answer", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Actor 响应消息类型必须以 Answer 结尾，实际: {answerName}");
        }
        var askPrefix = askName[..^"Ask".Length];
        var answerPrefix = answerName[..^"Answer".Length];
        if (!string.Equals(askPrefix, answerPrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Actor 消息对必须严格一一对应 (XxxAsk <-> XxxAnswer)，实际: {askName} -> {answerName}");
        }
        return askName;
    }

    public void RegisterHandler<TAsk, TAnswer>(
        bool allowSpawn,
        bool allowRequest,
        Func<Actor<TId, TState>, TAsk, bool, Task<TAnswer>> messageHandler)
        where TAsk : class, IMessage
        where TAnswer : class, IMessage
    {
        var askName = AssertProtoNaming<TAsk, TAnswer>();
        var askType = typeof(TAsk);
        var registeredHandler = new RegisteredHandler(
            allowSpawn,
            allowRequest,
            askName,
            async (actor, rawAsk, spawning) =>
            {
                return await messageHandler(actor, (TAsk)rawAsk, spawning);
            });

        if (!_handlers.TryAdd(askType, registeredHandler))
        {
            throw new InvalidOperationException($"Actor {TId.ActorTypeName} 重复注册消息处理器: {askName}");
        }
    }

    private static string FormatActorOrigin(TId actorId)
    {
        return $"{NodeContext.ProcessName}.{TId.ActorTypeName}({actorId})";
    }

    private ActorErrorKind? DispatchEnvelope(
        TId actorId,
        Type askType,
        IMessage payload,
        TState? initialState,
        TaskCompletionSource<IMessage>? replyCompletionSource)
    {
        if (!_handlers.TryGetValue(askType, out var registeredHandler))
        {
            return ActorErrorKind.HandlerNotFound;
        }

        if (initialState is not null && !(registeredHandler.AllowSpawn && !registeredHandler.AllowRequest))
        {
            return ActorErrorKind.InitialStateNotAllowed;
        }

        var callerOrigin = CallOrigin.CurrentOrNodeName();
        var rpcServicePrefix = CallOrigin.CurrentRpcServicePrefix;

        // 快路径：目标 Actor 已存在直接投递到其邮箱
        if (_actors.TryGetValue(actorId, out var existingActor))
        {
            if (!registeredHandler.AllowRequest)
            {
                return ActorErrorKind.AlreadyExists;
            }
            var requestEnvelope = new ActorEnvelope
            {
                AskType = askType,
                AskName = registeredHandler.AskName,
                Payload = payload,
                Spawning = false,
                CallerOrigin = callerOrigin,
                RpcServicePrefix = rpcServicePrefix,
                ReplyCompletionSource = replyCompletionSource
            };
            if (existingActor.TryPost(requestEnvelope))
            {
                return null;
            }
            if (!registeredHandler.AllowSpawn)
            {
                return ActorErrorKind.NotFound;
            }
        }
        else if (!registeredHandler.AllowSpawn)
        {
            return ActorErrorKind.NotFound;
        }

        if (Volatile.Read(ref _shuttingDown) != 0)
        {
            return ActorErrorKind.ShuttingDown;
        }

        // 慢路径：受控创建新 Actor 并启动其独立主循环（杜绝同 ID 并发双建）
        lock (_spawnGate)
        {
            if (Volatile.Read(ref _shuttingDown) != 0)
            {
                return ActorErrorKind.ShuttingDown;
            }

            if (_actors.TryGetValue(actorId, out var currentActor))
            {
                if (!registeredHandler.AllowRequest)
                {
                    return ActorErrorKind.AlreadyExists;
                }
                var reuseEnvelope = new ActorEnvelope
                {
                    AskType = askType,
                    AskName = registeredHandler.AskName,
                    Payload = payload,
                    Spawning = false,
                    CallerOrigin = callerOrigin,
                    RpcServicePrefix = rpcServicePrefix,
                    ReplyCompletionSource = replyCompletionSource
                };
                if (currentActor.TryPost(reuseEnvelope))
                {
                    return null;
                }
            }

            var spawnedActor = _actorFactory(actorId, initialState);
            var firstEnvelope = new ActorEnvelope
            {
                AskType = askType,
                AskName = registeredHandler.AskName,
                Payload = payload,
                Spawning = true,
                CallerOrigin = callerOrigin,
                RpcServicePrefix = rpcServicePrefix,
                ReplyCompletionSource = replyCompletionSource
            };

            _actors[actorId] = spawnedActor;
            spawnedActor.Start(this, firstEnvelope);
            return null;
        }
    }

    public async Task<TAnswer?> CallProtoAsync<TAsk, TAnswer>(TId actorId, TAsk askMessage, TState? initialState = null)
        where TAsk : class, IMessage
        where TAnswer : class, IMessage
    {
        // 同 Actor 自调用死锁防呆检测
        if (CallOrigin.CurrentActor is var (currentGroupType, currentId)
            && currentGroupType == typeof(ActorGroup<TId, TState>)
            && EqualityComparer<TId>.Default.Equals((TId)currentId, actorId))
        {
            throw new ActorException(
                ActorErrorKind.SelfCallDeadlock,
                $"禁止在 Actor 内部 CallProtoAsync 自身（避免邮箱自死锁）: {FormatActorOrigin(actorId)} -> {typeof(TAsk).Name}");
        }

        var replyCompletionSource = new TaskCompletionSource<IMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var dispatchError = DispatchEnvelope(actorId, typeof(TAsk), askMessage, initialState, replyCompletionSource);
        if (dispatchError is not null)
        {
            if (dispatchError is ActorErrorKind.NotFound or ActorErrorKind.AlreadyExists or ActorErrorKind.ShuttingDown)
            {
                return null;
            }
            Serilog.Log.Warning("Actor CallProto 分发失败: target={Target}, ask={Ask}, err={Err}",
                FormatActorOrigin(actorId), typeof(TAsk).Name, dispatchError);
            return null;
        }

        try
        {
            var answerMessage = await replyCompletionSource.Task;
            return (TAnswer)answerMessage;
        }
        catch (ActorException actorException) when (actorException.Kind is ActorErrorKind.NotFound or ActorErrorKind.ShuttingDown)
        {
            return null;
        }
        catch (Exception exception)
        {
            Serilog.Log.Error(exception, "Actor CallProto 执行失败: target={Target}, ask={Ask}",
                FormatActorOrigin(actorId), typeof(TAsk).Name);
            return null;
        }
    }

    public void PostProto<TAsk>(TId actorId, TAsk askMessage, TState? initialState = null)
        where TAsk : class, IMessage
    {
        var dispatchError = DispatchEnvelope(actorId, typeof(TAsk), askMessage, initialState, null);
        if (dispatchError is not null && dispatchError is not ActorErrorKind.NotFound and not ActorErrorKind.ShuttingDown)
        {
            Serilog.Log.Warning("Actor PostProto 投递失败: target={Target}, ask={Ask}, err={Err}",
                FormatActorOrigin(actorId), typeof(TAsk).Name, dispatchError);
        }
    }

    public void BroadcastProto<TAsk>(TAsk askMessage)
        where TAsk : class, IMessage<TAsk>
    {
        if (!_handlers.TryGetValue(typeof(TAsk), out var registeredHandler))
        {
            Serilog.Log.Warning("Actor {Type} BroadcastProto 未找到处理器: {Ask}", TId.ActorTypeName, typeof(TAsk).Name);
            return;
        }

        var callerOrigin = CallOrigin.CurrentOrNodeName();
        var rpcServicePrefix = CallOrigin.CurrentRpcServicePrefix;

        foreach (var actorEntry in _actors)
        {
            var broadcastEnvelope = new ActorEnvelope
            {
                AskType = typeof(TAsk),
                AskName = registeredHandler.AskName,
                Payload = askMessage.Clone(),
                Spawning = false,
                CallerOrigin = callerOrigin,
                RpcServicePrefix = rpcServicePrefix,
                ReplyCompletionSource = null
            };
            actorEntry.Value.TryPost(broadcastEnvelope);
        }
    }

    public async Task FinalizeProtoAsync<TAsk>(TAsk shutdownAsk)
        where TAsk : class, IMessage<TAsk>
    {
        Interlocked.Exchange(ref _shuttingDown, 1);
        var activeActors = _actors.Values.ToList();
        var callerOrigin = CallOrigin.CurrentOrNodeName();
        if (_handlers.TryGetValue(typeof(TAsk), out var registeredHandler))
        {
            foreach (var activeActor in activeActors)
            {
                activeActor.TryPost(new ActorEnvelope
                {
                    AskType = typeof(TAsk),
                    AskName = registeredHandler.AskName,
                    Payload = shutdownAsk.Clone(),
                    Spawning = false,
                    CallerOrigin = callerOrigin,
                    RpcServicePrefix = null,
                    ReplyCompletionSource = null
                });
            }
        }
        else
        {
            foreach (var activeActor in activeActors)
            {
                activeActor.CompleteMailbox();
            }
        }

        if (activeActors.Count > 0)
        {
            await Task.WhenAll(activeActors.Select(activeActor => activeActor.CompletedTask));
        }
    }
}
