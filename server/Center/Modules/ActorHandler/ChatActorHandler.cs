using Center.Modules.Chat;
using Center.Modules.Chat.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>ChatActor 邮箱消息绑定器（内存频道历史缓存 + 异步 Redis 备份）</summary>
public sealed class ChatActorHandler : IActorHandler
{
    [Inject] private ChatService _chatService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<ChatActor, ChatActorId, ChatActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.ChatActor）发送世界/本服/公会/队伍/私聊消息并实时路由广播。
        actorGroup.ProtoRequestSpawn<CenterChatSendAsk, CenterChatSendAnswer>((chatActor, chatSendAsk, _) => _chatService.HandleChatSendAsync(chatActor, chatSendAsk));

        //功能：（Game.PlayerActor -> Center.ChatActor）查询指定聊天频道的最近历史消息记录。
        actorGroup.ProtoRequestSpawn<CenterChatHistoryAsk, CenterChatHistoryAnswer>((chatActor, chatHistoryAsk, _) => _chatService.HandleChatHistoryAsync(chatActor, chatHistoryAsk));
    }
}
