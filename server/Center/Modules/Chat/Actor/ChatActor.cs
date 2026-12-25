using Common.Actor;

namespace Center.Modules.Chat.Actor;

/// <summary>多频道聊天领域 Actor（内存频道历史缓存 + 异步 Redis 持久化）</summary>
public sealed class ChatActor : Actor<ChatActorId, ChatActorState>
{
    public ChatActor(ChatActorId actorId, ChatActorState? actorState) : base(actorId, actorState)
    {
    }
}
