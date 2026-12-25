using Common.Actor;

namespace Center.Modules.WorldBoss.Actor;

/// <summary>世界 Boss 全局排期与击杀公告单例 ActorId</summary>
public readonly record struct WorldBossActorId(int Key) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "WorldBossMgrActor";
        }
    }

    public static WorldBossActorId Instance
    {
        get
        {
            return new WorldBossActorId(1);
        }
    }

    public override string ToString()
    {
        return Key.ToString();
    }
}
