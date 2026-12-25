using Common.Di;
using Game.ClientMessage;
using Game.Modules.Chat;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Chat.Handler;

/// <summary>多频道聊天发送处理器</summary>
public sealed class ChatSendHandler : IPlayerRequestHandler<ChatSendReq>
{
    [Inject] private ChatService _chatService = null!;

    public Task HandleAsync(PlayerActor playerActor, ChatSendReq chatSendReq)
    {
        return _chatService.HandleChatSendAsync(playerActor, chatSendReq);
    }
}