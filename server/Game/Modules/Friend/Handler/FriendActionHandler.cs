using Common.Di;
using Game.ClientMessage;
using Game.Modules.Friend;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Friend.Handler;

/// <summary>好友关系与赠礼操作处理器</summary>
public sealed class FriendActionHandler : IPlayerRequestHandler<FriendActionReq>
{
    [Inject] private FriendClientService _friendClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, FriendActionReq friendActionReq)
    {
        return _friendClientService.HandleFriendActionAsync(playerActor, friendActionReq);
    }
}
