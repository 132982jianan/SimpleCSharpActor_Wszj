using Common.Actor;
using Game.Net;

namespace Game.Modules.Session.Actor;

/// <summary>SessionActor 独占状态（绑定加密 WS 连接、AccountId、RoleId 与切服断开标记）</summary>
public sealed class SessionActorState : IActorState
{
    public long SessionId { get; }
    public GameClientConnection Connection { get; }
    public string? AccountId { get; set; }
    public long RoleId { get; set; }
    public bool IsTransferringOut { get; set; }

    public SessionActorState(long sessionId, GameClientConnection connection)
    {
        SessionId = sessionId;
        Connection = connection;
    }
}
