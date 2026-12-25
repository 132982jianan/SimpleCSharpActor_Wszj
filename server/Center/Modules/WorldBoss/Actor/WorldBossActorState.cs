using Common.Actor;
using Common.Db;

namespace Center.Modules.WorldBoss.Actor;

/// <summary>世界 Boss 独占状态（由 EnsureWorldBossStateAsync 首次加载初始化）</summary>
public sealed class WorldBossActorState : IActorState
{
    public Dictionary<string, DbWorldBoss> BossStates { get; } = new();
}
