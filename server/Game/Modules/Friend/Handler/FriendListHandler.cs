using Common.Di;
using Game.ClientMessage;
using Game.Modules.Friend;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Friend.Handler;

/// <summary>好友与黑名单列表查询处理器</summary>
public sealed class FriendListHandler : IPlayerRequestHandler<FriendListReq>
{
    [Inject] private FriendClientService _friendClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, FriendListReq friendListReq)
    {
        return _friendClientService.HandleFriendListAsync(playerActor, friendListReq);
    }
}
