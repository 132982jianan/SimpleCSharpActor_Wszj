using Common.Actor;

namespace Center.Modules.WorldBoss.Actor;

/// <summary>世界 Boss 调度 Actor</summary>
public sealed class WorldBossActor : Actor<WorldBossActorId, WorldBossActorState>
{
    public WorldBossActor(WorldBossActorId actorId, WorldBossActorState? actorState) : base(actorId, actorState)
    {
    }
}
