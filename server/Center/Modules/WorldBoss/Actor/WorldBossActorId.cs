using Common.Actor;

namespace Center.Modules.WorldBoss.Actor;

/// <summary>按 SectorId 分片的世界 Boss ActorId（0=跨服世界 Boss，正数=各区服本服世界 Boss，跨服与各区并发查询）</summary>
public readonly record struct WorldBossActorId(int SectorId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "WorldBossMgrActor";
        }
    }

    public override string ToString()
    {
        return SectorId.ToString();
    }
}
