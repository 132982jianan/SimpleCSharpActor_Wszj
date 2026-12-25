using Center.Modules.Friend.Actor;
using Center.Modules.Friend.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Friend;

/*
 功能：Center 单角色好友领域对外唯一服务入口（仅管理 FriendActor(RoleId)），高并发处理列表查询、移出黑名单(6)、送礼加好感(7)及双边落库提交。
 */
public sealed class FriendService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private FriendManager _friendManager = null!;

    /*
     功能：（CenterRpcImpl -> Center.FriendActor）直连角色专属 FriendActor 高并发查询好友、申请、黑名单与同区服推荐列表。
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
     功能：（CenterRpcImpl -> Center.FriendActor）直连角色专属 FriendActor 高并发处理单边操作（6=移出黑名单、7=送礼加好感）。
     */
    public async Task<CenterFriendActionAnswer> SingleFriendActionAsync(CenterFriendActionAsk friendActionAsk)
    {
        var answer = await _actorManager.CallProtoAsync<FriendActorId, FriendActorState, CenterFriendActionAsk, CenterFriendActionAnswer>(
            new FriendActorId(friendActionAsk.RoleId),
            friendActionAsk);
        return answer ?? new CenterFriendActionAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "好友服务繁忙"
        };
    }

    /*
     功能：（Center.FriendMgrService -> Center.FriendActor）拉取指定角色相对目标的好友数量、关系与拉黑快照。
     */
    public Task<FriendSnapshotAnswer?> GetFriendSnapshotAsync(long roleId, long peerRoleId)
    {
        return _actorManager.CallProtoAsync<FriendActorId, FriendActorState, FriendSnapshotAsk, FriendSnapshotAnswer>(
            new FriendActorId(roleId),
            new FriendSnapshotAsk { PeerRoleId = peerRoleId });
    }

    /*
     功能：（Center.FriendMgrService -> Center.FriendActor）向指定角色 FriendActor 提交已通过校验的双边关系变更。
     */
    public Task<FriendApplyBilateralAnswer?> ApplyBilateralAsync(long roleId, int actionType, long peerRoleId, bool isInitiator)
    {
        return _actorManager.CallProtoAsync<FriendActorId, FriendActorState, FriendApplyBilateralAsk, FriendApplyBilateralAnswer>(
            new FriendActorId(roleId),
            new FriendApplyBilateralAsk
            {
                ActionType = actionType,
                PeerRoleId = peerRoleId,
                IsInitiator = isInitiator
            });
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理好友列表查询消息。
     */
    public Task<CenterFriendListAnswer> HandleFriendListAsync(FriendActor friendActor, CenterFriendListAsk friendListAsk)
    {
        return _friendManager.HandleFriendListAsync(friendActor, friendListAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理单边好友操作消息（移出黑名单、送礼加好感）。
     */
    public Task<CenterFriendActionAnswer> HandleSingleFriendActionAsync(FriendActor friendActor, CenterFriendActionAsk friendActionAsk)
    {
        return _friendManager.HandleSingleFriendActionAsync(friendActor, friendActionAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理快照查询消息。
     */
    public Task<FriendSnapshotAnswer> HandleFriendSnapshotAsync(FriendActor friendActor, FriendSnapshotAsk snapshotAsk)
    {
        return _friendManager.HandleFriendSnapshotAsync(friendActor, snapshotAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理双边关系提交消息。
     */
    public Task<FriendApplyBilateralAnswer> HandleApplyBilateralAsync(FriendActor friendActor, FriendApplyBilateralAsk applyAsk)
    {
        return _friendManager.HandleApplyBilateralAsync(friendActor, applyAsk);
    }
}
