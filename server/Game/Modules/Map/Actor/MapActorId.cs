using Common.Actor;

namespace Game.Modules.Map.Actor;

/// <summary>单张 3D 地图实例（分线或副本）的 ActorId</summary>
public readonly record struct MapActorId(long MapInstanceId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "MapActor";
        }
    }

    public override string ToString()
    {
        return MapInstanceId.ToString();
    }
}
