using Center.Modules.Friend;
using Center.Modules.Friend.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>FriendActor 邮箱消息绑定器（按 RoleId 分片隔离，单玩家独立邮箱高并发处理）</summary>
public sealed class FriendActorHandler : IActorHandler
{
    [Inject] private FriendService _friendService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<FriendActor, FriendActorId, FriendActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.FriendActor）查询当前角色自己的好友、申请与黑名单列表。
        actorGroup.ProtoRequestSpawn<CenterFriendListAsk, CenterFriendListAnswer>((friendActor, friendListAsk, _) => _friendService.HandleFriendListAsync(friendActor, friendListAsk));

        //功能：（Game.PlayerActor -> Center.FriendActor）执行当前角色自身的好友申请校验/同意/拒绝/删友/拉黑/解除拉黑/赠礼操作。
        actorGroup.ProtoRequestSpawn<CenterFriendActionAsk, CenterFriendActionAnswer>((friendActor, friendActionAsk, _) => _friendService.HandleFriendActionAsync(friendActor, friendActionAsk));

        /*******************非玩家请求*******************/

        //功能：（Center.FriendService -> 目标 Center.FriendActor）双边好友操作（申请/同意/删友）同步更新目标角色自身集合。
        actorGroup.ProtoRequestSpawn<FriendSyncAsk, FriendSyncAnswer>((friendActor, friendSyncAsk, _) => _friendService.HandleFriendSyncAsync(friendActor, friendSyncAsk));
    }
}
