using Center.Modules.FriendMgr.Actor;
using Center.Modules.FriendMgr.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.FriendMgr;

/*
 功能：Center 按区服分片的好友管理中枢对外唯一服务入口，串行调度同区服双边好友操作（申请/同意/拒绝/删友/拉黑）。
 */
public sealed class FriendMgrService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private FriendMgrManager _friendMgrManager = null!;

    /*
     功能：（CenterRpcImpl -> Center.FriendMgrActor）按区服路由至对应 FriendMgrActor 串行执行双边好友操作与上限校验。
     */
    public async Task<CenterFriendActionAnswer> BilateralFriendActionAsync(CenterFriendActionAsk friendActionAsk)
    {
        var sectorId = Math.Max(1, friendActionAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<FriendMgrActorId, FriendMgrActorState, CenterFriendActionAsk, CenterFriendActionAnswer>(
            new FriendMgrActorId(sectorId),
            friendActionAsk);
        return answer ?? new CenterFriendActionAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "好友服务繁忙"
        };
    }

    /*
     功能：（Center.FriendMgrActor 邮箱内）受理双边好友操作消息，委托 FriendMgrManager 校验同区服与上限后落库。
     */
    public Task<CenterFriendActionAnswer> HandleBilateralFriendActionAsync(FriendMgrActor friendMgrActor, CenterFriendActionAsk friendActionAsk)
    {
        return _friendMgrManager.HandleBilateralFriendActionAsync(friendMgrActor, friendActionAsk);
    }
}
