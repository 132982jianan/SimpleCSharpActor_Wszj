using Common.Actor;

namespace Center.Modules.CrossMapRoute.Actor;

/// <summary>跨服地图分线与动态副本路由调度 Actor</summary>
public sealed class CrossMapRouteActor : Actor<CrossMapRouteActorId, CrossMapRouteActorState>
{
    public CrossMapRouteActor(CrossMapRouteActorId actorId, CrossMapRouteActorState? actorState) : base(actorId, actorState)
    {
    }
}
