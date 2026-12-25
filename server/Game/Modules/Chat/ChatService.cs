using Common.Di;
using Common.Service;
using Game.Modules.Chat.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Chat;

/*
 功能：多频道聊天对外唯一服务入口，统一将玩家聊天发送与历史查询请求委托至 ChatManager 编排。
 */
public sealed class ChatService : IService
{
    [Inject] private ChatManager _chatManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor / Center.ChatActor）发送多频道聊天消息。
     */
    public Task HandleChatSendAsync(PlayerActor playerActor, ChatSendReq chatSendReq)
    {
        return _chatManager.HandleChatSendAsync(playerActor, chatSendReq);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.ChatActor）拉取指定频道聊天历史记录。
     */
    public Task HandleChatHistoryAsync(PlayerActor playerActor, ChatHistoryReq chatHistoryReq)
    {
        return _chatManager.HandleChatHistoryAsync(playerActor, chatHistoryReq);
    }
}
