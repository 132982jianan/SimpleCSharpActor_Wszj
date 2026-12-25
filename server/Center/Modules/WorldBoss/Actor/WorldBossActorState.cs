using Common.Actor;
using Common.Db;

namespace Center.Modules.WorldBoss.Actor;

/// <summary>世界 Boss 独占状态（支持脏状态异步批量刷盘）</summary>
public sealed class WorldBossActorState : IActorState
{
    public bool LoadedFromDb { get; set; }
    public Dictionary<string, DbWorldBoss> BossStates { get; } = new();
    public HashSet<string> DirtyBossKeys { get; } = new(StringComparer.Ordinal);
}
