using Common.Di;
using Game.ClientMessage;
using Game.Modules.Chat;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Chat.Handler;

/// <summary>好友与黑名单操作处理器</summary>
public sealed class FriendActionHandler : IPlayerRequestHandler<FriendActionReq>
{
    [Inject] private ChatService _chatService = null!;

    public Task HandleAsync(PlayerActor playerActor, FriendActionReq friendActionReq)
    {
        return _chatService.HandleFriendActionAsync(playerActor, friendActionReq);
    }
}