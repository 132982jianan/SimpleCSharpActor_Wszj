using Center.Modules.Friend;
using Center.Modules.Friend.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>FriendMgrActor 单例邮箱消息绑定器（仅串行协调跨角色双边好友操作与上限校验，防止多人并发同意超上限）</summary>
public sealed class FriendMgrActorHandler : IActorHandler
{
    [Inject] private FriendService _friendService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<FriendMgrActor, FriendMgrActorId, FriendMgrActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.FriendMgrActor）串行校验双方好友上限并协调双方 FriendActor 原子执行申请/同意/拒绝/删友/拉黑。
        actorGroup.ProtoRequestSpawn<CenterFriendActionAsk, CenterFriendActionAnswer>((friendMgrActor, friendActionAsk, _) => _friendService.HandleBilateralFriendActionAsync(friendMgrActor, friendActionAsk));

        /*******************非玩家请求*******************/
    }
}
