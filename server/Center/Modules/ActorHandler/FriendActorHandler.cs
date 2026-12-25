using Center.Modules.Friend;
using Center.Modules.Friend.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>FriendActor 邮箱消息绑定器（按 RoleId 分片，高并发处理单人查询、送礼、解除拉黑与来自 FriendMgrActor 的状态提交）</summary>
public sealed class FriendActorHandler : IActorHandler
{
    [Inject] private FriendService _friendService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<FriendActor, FriendActorId, FriendActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.FriendActor）高并发查询当前角色的好友、申请、黑名单与推荐好友列表。
        actorGroup.ProtoRequestSpawn<CenterFriendListAsk, CenterFriendListAnswer>((friendActor, friendListAsk, _) => _friendService.HandleFriendListAsync(friendActor, friendListAsk));

        //功能：（Game.PlayerActor -> Center.FriendActor）高并发处理单边好友操作（6=移出黑名单、7=送礼加好感，无需串行校验对方上限）。
        actorGroup.ProtoRequestSpawn<CenterFriendActionAsk, CenterFriendActionAnswer>((friendActor, friendActionAsk, _) => _friendService.HandleSingleFriendActionAsync(friendActor, friendActionAsk));

        /*******************非玩家请求*******************/

        //功能：（Center.FriendMgrActor -> Center.FriendActor）读取单角色相对目标的好友数量、关系与拉黑快照，供双边上限校验使用。
        actorGroup.ProtoRequestSpawn<FriendSnapshotAsk, FriendSnapshotAnswer>((friendActor, snapshotAsk, _) => _friendService.HandleFriendSnapshotAsync(friendActor, snapshotAsk));

        //功能：（Center.FriendMgrActor -> Center.FriendActor）提交已通过上限校验的双边好友关系变更（1=申请、2=同意、3=拒绝、4=删友、5=拉黑）并落库。
        actorGroup.ProtoRequestSpawn<FriendApplyBilateralAsk, FriendApplyBilateralAnswer>((friendActor, applyAsk, _) => _friendService.HandleApplyBilateralAsync(friendActor, applyAsk));
    }
}
