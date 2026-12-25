using Center.Modules.Friend.Actor;
using Center.Modules.Friend.Manager;
using Center.Modules.Cache.CenterPlayerInfo;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Friend;

/*
 功能：Center 好友领域对外唯一服务入口，按 RoleId 路由至各自独立的 FriendActor，并在邮箱外协调双边关系同步（零交叉互调死锁）。
 */
public sealed class FriendService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private FriendManager _friendManager = null!;

    /*
     功能：（CenterRpcImpl -> Center.FriendActor）向目标角色专属 FriendActor 发起好友、申请与黑名单列表查询请求。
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
     功能：（CenterRpcImpl -> Center.FriendActor）先校验目标存在并执行己方 FriendActor，再对双边操作（申请/同意/删友）同步至目标 FriendActor。
     */
    public async Task<CenterFriendActionAnswer> FriendActionAsync(CenterFriendActionAsk friendActionAsk)
    {
        var friendActionReq = friendActionAsk.Req ?? new FriendActionReq();
        var targetRoleId = friendActionReq.TargetRoleId;
        if (targetRoleId <= 0L || targetRoleId == friendActionAsk.RoleId)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家非法" };
        }

        var targetPlayerInfo = await _playerMgrService.GetPlayerInfoAsync(targetRoleId);
        if (targetPlayerInfo is null)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家不存在" };
        }

        // 1. 先在己方 FriendActor 邮箱内串行执行自身状态变更
        var selfAnswer = await _actorManager.CallProtoAsync<FriendActorId, FriendActorState, CenterFriendActionAsk, CenterFriendActionAnswer>(
            new FriendActorId(friendActionAsk.RoleId),
            friendActionAsk);
        if (selfAnswer is null)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "好友服务繁忙" };
        }
        if (!selfAnswer.Ok)
        {
            return selfAnswer;
        }

        // 2. 双边操作（1=申请、2=同意、4=删友）在己方邮箱退出后再通知目标 FriendActor，彻底杜绝 A<->B 互调死锁
        if (friendActionReq.ActionType is 1 or 2 or 4)
        {
            await _actorManager.CallProtoAsync<FriendActorId, FriendActorState, FriendSyncAsk, FriendSyncAnswer>(
                new FriendActorId(targetRoleId),
                new FriendSyncAsk
                {
                    ActionType = friendActionReq.ActionType,
                    FromRoleId = friendActionAsk.RoleId
                });
        }

        return selfAnswer;
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理好友列表查询消息，委托 FriendManager 读取自身好友集合。
     */
    public Task<CenterFriendListAnswer> HandleFriendListAsync(FriendActor friendActor, CenterFriendListAsk friendListAsk)
    {
        return _friendManager.HandleFriendListAsync(friendActor, friendListAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理好友操作消息，委托 FriendManager 先改内存再落库。
     */
    public Task<CenterFriendActionAnswer> HandleFriendActionAsync(FriendActor friendActor, CenterFriendActionAsk friendActionAsk)
    {
        return _friendManager.HandleFriendActionAsync(friendActor, friendActionAsk);
    }

    /*
     功能：（Center.FriendActor 邮箱内）受理双边好友关系同步消息，委托 FriendManager 更新目标自身集合并落库。
     */
    public Task<FriendSyncAnswer> HandleFriendSyncAsync(FriendActor friendActor, FriendSyncAsk friendSyncAsk)
    {
        return _friendManager.HandleFriendSyncAsync(friendActor, friendSyncAsk);
    }
}
