using Center.Modules.SocialChat.Manager;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.SocialChat;

/*
功能：Center 好友、多频道聊天与运维邮件对外唯一服务入口，负责受理 gRPC 与 Daemon 运维回调并委托 SocialChatManager 处理。
*/
public sealed class SocialChatService : IService
{
    [Inject] private SocialChatManager _socialChatManager = null!;

    /*
    功能：（CenterRpcImpl -> SocialChatService -> SocialChatManager）受理好友、申请与黑名单列表查询请求。
    */
    public Task<CenterFriendListAnswer> FriendListAsync(CenterFriendListAsk listAsk)
    {
        return _socialChatManager.HandleFriendListAsync(listAsk);
    }

    /*
    功能：（CenterRpcImpl -> SocialChatService -> SocialChatManager）受理好友关系操作（申请/同意/拒绝/删除/拉黑/送礼）请求。
    */
    public Task<CenterFriendActionAnswer> FriendActionAsync(CenterFriendActionAsk actionAsk)
    {
        return _socialChatManager.HandleFriendActionAsync(actionAsk);
    }

    /*
    功能：（CenterRpcImpl -> SocialChatService -> SocialChatManager）受理多频道聊天发送请求并路由广播。
    */
    public Task<CenterChatSendAnswer> ChatSendAsync(CenterChatSendAsk sendAsk)
    {
        return _socialChatManager.HandleChatSendAsync(sendAsk);
    }

    /*
    功能：（CenterRpcImpl -> SocialChatService -> SocialChatManager）受理指定频道聊天历史拉取请求。
    */
    public Task<CenterChatHistoryAnswer> ChatHistoryAsync(CenterChatHistoryAsk historyAsk)
    {
        return _socialChatManager.HandleChatHistoryAsync(historyAsk);
    }

    /*
    功能：（Daemon -> Center.DaemonRpcImpl -> SocialChatService）受理运维后台群发或单发补偿邮件请求。
    */
    public Task<(bool Ok, string Message)> HandleOpsMailAsync(DaemonOpsMailAsk opsMailAsk)
    {
        return _socialChatManager.HandleOpsMailAsync(opsMailAsk);
    }
}
