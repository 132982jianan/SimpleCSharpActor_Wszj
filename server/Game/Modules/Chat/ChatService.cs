using Common.Di;
using Common.Service;
using Game.Modules.Chat.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Chat;

/*
 功能：好友与多频道聊天对外唯一服务入口，统一将玩家社交与聊天请求委托至 ChatManager 编排。
 */
public sealed class ChatService : IService
{
    [Inject] private ChatManager _chatManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.SocialChatService）查询好友、申请与黑名单列表。
     */
    public Task HandleFriendListAsync(PlayerActor playerActor, FriendListReq req)
    {
        return _chatManager.HandleFriendListAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.SocialChatService）执行添加、同意、删除或拉黑好友操作。
     */
    public Task HandleFriendActionAsync(PlayerActor playerActor, FriendActionReq req)
    {
        return _chatManager.HandleFriendActionAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor / Center.SocialChatService）发送多频道聊天消息。
     */
    public Task HandleChatSendAsync(PlayerActor playerActor, ChatSendReq req)
    {
        return _chatManager.HandleChatSendAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.SocialChatService）拉取指定频道聊天历史记录。
     */
    public Task HandleChatHistoryAsync(PlayerActor playerActor, ChatHistoryReq req)
    {
        return _chatManager.HandleChatHistoryAsync(playerActor, req);
    }
}
