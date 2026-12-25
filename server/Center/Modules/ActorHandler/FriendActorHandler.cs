using Center.Modules.Friend;
using Center.Modules.Friend.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>FriendActor 邮箱消息绑定器（查询走内存缓存，变更先改内存再落库）</summary>
public sealed class FriendActorHandler : IActorHandler
{
    [Inject] private FriendService _friendService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<FriendActor, FriendActorId, FriendActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.FriendActor）查询角色好友、申请与黑名单列表。
        actorGroup.ProtoRequestSpawn<CenterFriendListAsk, CenterFriendListAnswer>((friendActor, friendListAsk, _) => _friendService.HandleFriendListAsync(friendActor, friendListAsk));

        //功能：（Game.PlayerActor -> Center.FriendActor）原子执行申请/同意/拒绝/删友/拉黑/解除拉黑/赠礼操作。
        actorGroup.ProtoRequestSpawn<CenterFriendActionAsk, CenterFriendActionAnswer>((friendActor, friendActionAsk, _) => _friendService.HandleFriendActionAsync(friendActor, friendActionAsk));
    }
}
