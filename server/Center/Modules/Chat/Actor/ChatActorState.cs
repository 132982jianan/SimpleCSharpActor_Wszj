using Common.Actor;
using Proto;

namespace Center.Modules.Chat.Actor;

/// <summary>多频道聊天独占内存状态（维护各频道最近历史消息队列与已从 Redis 恢复的频道集合）</summary>
public sealed class ChatActorState : IActorState
{
    public Dictionary<string, List<ChatMessageEntry>> ChannelHistories { get; } = new(StringComparer.Ordinal);
    public HashSet<string> LoadedHistoryKeys { get; } = new(StringComparer.Ordinal);
}
