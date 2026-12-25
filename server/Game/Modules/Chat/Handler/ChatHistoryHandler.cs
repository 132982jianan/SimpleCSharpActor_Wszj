using Common.Di;
using Game.ClientMessage;
using Game.Modules.Chat;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Chat.Handler;

/// <summary>频道聊天历史查询处理器</summary>
public sealed class ChatHistoryHandler : IPlayerRequestHandler<ChatHistoryReq>
{
    [Inject] private ChatService _chatService = null!;

    public Task HandleAsync(PlayerActor playerActor, ChatHistoryReq chatHistoryReq)
    {
        return _chatService.HandleChatHistoryAsync(playerActor, chatHistoryReq);
    }
}