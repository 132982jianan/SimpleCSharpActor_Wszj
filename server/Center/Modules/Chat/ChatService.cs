using Center.Modules.Chat.Actor;
using Center.Modules.Chat.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Chat;

/*
 功能：Center 多频道聊天对外唯一服务入口，负责向 ChatActor 投递发消息与拉历史请求及承接邮箱回调。
 */
public sealed class ChatService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private ChatManager _chatManager = null!;

    /*
     功能：（CenterRpcImpl -> Center.ChatActor）向 ChatActor 发起发送多频道聊天消息 CallProtoAsync 请求。
     */
    public async Task<CenterChatSendAnswer> ChatSendAsync(CenterChatSendAsk chatSendAsk)
    {
        var answer = await _actorManager.CallProtoAsync<ChatActorId, ChatActorState, CenterChatSendAsk, CenterChatSendAnswer>(
            ChatActorId.Instance,
            chatSendAsk);
        return answer ?? new CenterChatSendAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "聊天服务繁忙"
        };
    }

    /*
     功能：（CenterRpcImpl -> Center.ChatActor）向 ChatActor 发起拉取频道聊天历史 CallProtoAsync 请求。
     */
    public async Task<CenterChatHistoryAnswer> ChatHistoryAsync(CenterChatHistoryAsk chatHistoryAsk)
    {
        var answer = await _actorManager.CallProtoAsync<ChatActorId, ChatActorState, CenterChatHistoryAsk, CenterChatHistoryAnswer>(
            ChatActorId.Instance,
            chatHistoryAsk);
        return answer ?? new CenterChatHistoryAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "聊天服务繁忙"
        };
    }

    /*
     功能：（Center.ChatActor 邮箱内）受理多频道聊天发送消息，委托 ChatManager 缓存历史并按频道分发推送。
     */
    public Task<CenterChatSendAnswer> HandleChatSendAsync(ChatActor chatActor, CenterChatSendAsk chatSendAsk)
    {
        return _chatManager.HandleChatSendAsync(chatActor, chatSendAsk);
    }

    /*
     功能：（Center.ChatActor 邮箱内）受理频道聊天历史查询消息，委托 ChatManager 从内存历史队列读取返回。
     */
    public Task<CenterChatHistoryAnswer> HandleChatHistoryAsync(ChatActor chatActor, CenterChatHistoryAsk chatHistoryAsk)
    {
        return _chatManager.HandleChatHistoryAsync(chatActor, chatHistoryAsk);
    }
}
