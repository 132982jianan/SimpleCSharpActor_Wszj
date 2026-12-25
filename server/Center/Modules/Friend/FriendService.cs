using Center.Modules.Friend.Actor;
using Center.Modules.Friend.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Friend;

/*
 功能：Center 好友领域对外唯一服务入口，负责向 FriendActor 投递查询与关系变更消息、驱动周期性批量刷盘与优雅停服排空。
 */
public sealed class FriendService : IService
{
    private const int FlushIntervalSeconds = 10;

    [Inject] private ActorManager _actorManager = null!;
    [Inject] private FriendManager _friendManager = null!;

    private CancellationTokenSource? _flushTimerCancellationSource;

    /*
     功能：（CenterStart -> Center.FriendService -> Center.FriendActor）启动周期性好友脏数据批量刷盘定时任务。
     */
    public Task OnAfterInitAsync()
    {
        _flushTimerCancellationSource = new CancellationTokenSource();
        var cancellationToken = _flushTimerCancellationSource.Token;

        _ = Task.Run(async () =>
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(FlushIntervalSeconds), cancellationToken);
                    _actorManager.BroadcastProto<FriendActorId, FriendActorState, FriendFlushAsk>(
                        new FriendFlushAsk { Force = false });
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }, cancellationToken);
        return Task.CompletedTask;
    }

    /*
     功能：（CenterStart -> Center.FriendService -> Center.FriendActor）优雅停服时停止定时任务并强制刷盘排空 FriendActor。
     */
    public async Task OnShutdownAsync()
    {
        _flushTimerCancellationSource?.Cancel();
        await _actorManager.FinalizeProtoAsync<FriendActorId, FriendActorState, FriendShutdownAsk>(new FriendShutdownAsk());
    }

    /*
     功能：（CenterRpcImpl -> Center.FriendActor）向 FriendActor 发起查询好友、申请与黑名单列表 CallProtoAsync 请求。
     */
    public async Task<CenterFriendListAnswer> FriendListAsync(CenterFriendListAsk friendListAsk)
    {
        var answer = await _actorManager.CallProtoAsync<FriendActorId, FriendActorState, CenterFriendListAsk, CenterFriendListAnswer>(
            FriendActorId.Instance,
            friendListAsk);
        return answer ?? new CenterFriendListAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "好友服务繁忙"
        };
    }

    /*
     功能：（CenterRpcImpl -> Center.FriendActor）向 FriendActor 发起好友关系操作 CallProtoAsync 请求。
     */
    public async Task<CenterFriendActionAnswer> FriendActionAsync(CenterFriendActionAsk friendActionAsk)
    {
        var answer = await _actorManager.CallProtoAsync<FriendActorId, FriendActorState, CenterFriendActionAsk, CenterFriendActionAnswer>(
            FriendActorId.Instance,
            friendActionAsk);
        return answer ?? new CenterFriendActionAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "好友服务繁忙"
        };
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理好友列表查询消息，委托 FriendManager 从内存态读取返回。
     */
    public Task<CenterFriendListAnswer> HandleFriendListAsync(FriendActor friendActor, CenterFriendListAsk friendListAsk)
    {
        return _friendManager.HandleFriendListAsync(friendActor, friendListAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理好友关系变更消息，委托 FriendManager 原子更新内存并登记脏刷盘。
     */
    public Task<CenterFriendActionAnswer> HandleFriendActionAsync(FriendActor friendActor, CenterFriendActionAsk friendActionAsk)
    {
        return _friendManager.HandleFriendActionAsync(friendActor, friendActionAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理周期刷盘消息，委托 FriendManager 批量落库脏好友文档。
     */
    public Task<FriendFlushAnswer> HandleFriendFlushAsync(FriendActor friendActor, FriendFlushAsk friendFlushAsk)
    {
        return _friendManager.HandleFriendFlushAsync(friendActor, friendFlushAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理优雅停服消息，委托 FriendManager 强制落库后关闭 Actor。
     */
    public Task<FriendShutdownAnswer> HandleFriendShutdownAsync(FriendActor friendActor, FriendShutdownAsk friendShutdownAsk)
    {
        return _friendManager.HandleFriendShutdownAsync(friendActor, friendShutdownAsk);
    }
}
