using Center.Modules.Friend.Actor;
using Center.Modules.Friend.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Friend;

/*
 功能：Center 好友领域对外唯一服务入口，负责向 FriendActor 投递查询与关系变更消息及承接邮箱回调。
 */
public sealed class FriendService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private FriendManager _friendManager = null!;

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
     功能：（Center.FriendActor 邮箱内）受理好友关系变更消息，委托 FriendManager 先更新内存再落库。
     */
    public Task<CenterFriendActionAnswer> HandleFriendActionAsync(FriendActor friendActor, CenterFriendActionAsk friendActionAsk)
    {
        return _friendManager.HandleFriendActionAsync(friendActor, friendActionAsk);
    }
}
