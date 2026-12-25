using Common.Actor;

namespace Center.Modules.Match.Actor;

/// <summary>单条跨服匹配队列独占内存状态</summary>
public sealed class MatchActorState : IActorState
{
    public List<MatchQueueEntry> Queue { get; } = new();
}

/// <summary>单条匹配排队记录</summary>
public sealed class MatchQueueEntry
{
    public long RoleId { get; set; }
    public int SectorId { get; set; }
    public int CurrentNodeId { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public int MatchMode { get; set; }
    public int DungeonId { get; set; }
}
