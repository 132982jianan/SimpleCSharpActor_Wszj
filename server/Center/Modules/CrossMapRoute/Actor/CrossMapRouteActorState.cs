using Common.Actor;

namespace Center.Modules.CrossMapRoute.Actor;

/// <summary>跨服地图分线与活跃动态副本映射独占状态</summary>
public sealed class CrossMapRouteActorState : IActorState
{
    public Dictionary<long, int> ActiveDynamicMaps { get; } = new();
}
