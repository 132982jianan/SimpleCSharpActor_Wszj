using Common.Di;
using Game.ClientMessage;
using Game.Modules.Chat;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Chat.Handler;

/// <summary>查询好友列表处理器</summary>
public sealed class FriendListHandler : IPlayerRequestHandler<FriendListReq>
{
    [Inject] private ChatService _chatService = null!;

    public Task HandleAsync(PlayerActor playerActor, FriendListReq friendListReq)
    {
        return _chatService.HandleFriendListAsync(playerActor, friendListReq);
    }
}