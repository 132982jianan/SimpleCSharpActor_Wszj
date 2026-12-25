using Common.Actor;
using Common.Db;

namespace Game.Modules.Player.Actor;

/// <summary>PlayerActor 独占内存状态（持有 DbRole 主档、当前地图实例与分层属性快照）</summary>
public sealed class PlayerActorState : IActorState
{
    public string AccountId { get; set; } = string.Empty;
    public string LoginName { get; set; } = string.Empty;
    public long SessionId { get; set; }
    public DbRole DbRole { get; set; } = new();
    public long CurrentMapInstanceId { get; set; }
    public int CurrentLineId { get; set; } = 1;
    public long TeamId { get; set; }
    public bool Dirty { get; set; }
    public bool IsTransferringOut { get; set; }
    public Dictionary<int, long> BaseAttrsSnapshot { get; set; } = new();
}
