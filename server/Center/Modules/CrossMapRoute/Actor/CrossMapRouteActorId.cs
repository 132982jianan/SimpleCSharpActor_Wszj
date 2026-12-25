using Common.Actor;

namespace Center.Modules.CrossMapRoute.Actor;

/// <summary>跨服地图分线与动态副本路由调度单例 ActorId</summary>
public readonly record struct CrossMapRouteActorId(int Key) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "CrossMapRouteActor";
        }
    }

    public static CrossMapRouteActorId Instance
    {
        get
        {
            return new CrossMapRouteActorId(1);
        }
    }

    public override string ToString()
    {
        return Key.ToString();
    }
}
