using Common.Actor;
using Proto;

namespace Center.Modules.Chat.Actor;

/// <summary>单频道聊天独占内存状态（仅持有当前频道的最近历史消息列表）</summary>
public sealed class ChatActorState : IActorState
{
    public List<ChatMessageEntry> Messages { get; } = new();
}
