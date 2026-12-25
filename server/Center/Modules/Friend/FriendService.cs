using Center.Modules.Friend.Actor;
using Center.Modules.Friend.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Friend;

/*
 功能：Center 好友领域对外唯一服务入口，采用两层 Actor 分流：
 1. 列表查询、移出黑名单(6)、送礼加好感(7) 等单角色操作直连 FriendActor(RoleId) 高并发执行；
 2. 申请(1)、同意(2)、拒绝(3)、删友(4)、拉黑(5) 等涉及双边关系与双方好友上限的操作串行路由至单例 FriendMgrActor，再单向提交给双方 FriendActor。
 */
public sealed class FriendService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private FriendManager _friendManager = null!;

    /*
     功能：（CenterRpcImpl -> Center.FriendActor）直连目标角色专属 FriendActor 高并发查询好友、申请、黑名单与推荐列表。
     */
    public async Task<CenterFriendListAnswer> FriendListAsync(CenterFriendListAsk friendListAsk)
    {
        var answer = await _actorManager.CallProtoAsync<FriendActorId, FriendActorState, CenterFriendListAsk, CenterFriendListAnswer>(
            new FriendActorId(friendListAsk.RoleId),
            friendListAsk);
        return answer ?? new CenterFriendListAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "好友服务繁忙"
        };
    }

    /*
     功能：（CenterRpcImpl -> Center.FriendActor / Center.FriendMgrActor）按操作类型分流：单边操作直连 FriendActor 高并发执行，双边上限操作串行进入 FriendMgrActor。
     */
    public async Task<CenterFriendActionAnswer> FriendActionAsync(CenterFriendActionAsk friendActionAsk)
    {
        var actionType = friendActionAsk.Req?.ActionType ?? 0;
        if (actionType is 6 or 7)
        {
            var singleAnswer = await _actorManager.CallProtoAsync<FriendActorId, FriendActorState, CenterFriendActionAsk, CenterFriendActionAnswer>(
                new FriendActorId(friendActionAsk.RoleId),
                friendActionAsk);
            return singleAnswer ?? new CenterFriendActionAnswer
            {
                Ok = false,
                ErrorCode = (int)ErrorCode.ErrServerBusy,
                Message = "好友服务繁忙"
            };
        }

        var bilateralAnswer = await _actorManager.CallProtoAsync<FriendMgrActorId, FriendMgrActorState, CenterFriendActionAsk, CenterFriendActionAnswer>(
            FriendMgrActorId.Instance,
            friendActionAsk);
        return bilateralAnswer ?? new CenterFriendActionAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "好友服务繁忙"
        };
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理好友列表查询消息，委托 FriendManager 读取当前角色好友集合与推荐列表。
     */
    public Task<CenterFriendListAnswer> HandleFriendListAsync(FriendActor friendActor, CenterFriendListAsk friendListAsk)
    {
        return _friendManager.HandleFriendListAsync(friendActor, friendListAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理单边好友操作消息（移出黑名单、送礼加好感），委托 FriendManager 高并发执行。
     */
    public Task<CenterFriendActionAnswer> HandleSingleFriendActionAsync(FriendActor friendActor, CenterFriendActionAsk friendActionAsk)
    {
        return _friendManager.HandleSingleFriendActionAsync(friendActor, friendActionAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理 FriendMgrActor 的快照查询消息，返回当前角色好友数量与相对目标的关系状态。
     */
    public Task<FriendSnapshotAnswer> HandleFriendSnapshotAsync(FriendActor friendActor, FriendSnapshotAsk snapshotAsk)
    {
        return _friendManager.HandleFriendSnapshotAsync(friendActor, snapshotAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理 FriendMgrActor 下发的双边关系提交消息，更新独占 DbFriend 并落库。
     */
    public Task<FriendApplyBilateralAnswer> HandleApplyBilateralAsync(FriendActor friendActor, FriendApplyBilateralAsk applyAsk)
    {
        return _friendManager.HandleApplyBilateralAsync(friendActor, applyAsk);
    }

    /*
     功能：（Center.FriendMgrActor 邮箱内）串行校验双方好友上限与拉黑状态，并协调双方 FriendActor 原子落库。
     */
    public Task<CenterFriendActionAnswer> HandleBilateralFriendActionAsync(FriendMgrActor friendMgrActor, CenterFriendActionAsk friendActionAsk)
    {
        return _friendManager.HandleBilateralFriendActionAsync(friendMgrActor, friendActionAsk);
    }
}
