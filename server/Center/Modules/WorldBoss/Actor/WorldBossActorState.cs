using Common.Actor;
using Common.Db;

namespace Center.Modules.WorldBoss.Actor;

/// <summary>世界 Boss 独占状态</summary>
public sealed class WorldBossActorState : IActorState
{
    public bool LoadedFromDb { get; set; }
    public Dictionary<string, DbWorldBoss> BossStates { get; } = new();
}
