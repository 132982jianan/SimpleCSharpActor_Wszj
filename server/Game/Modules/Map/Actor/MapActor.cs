using Common.Actor;

namespace Game.Modules.Map.Actor;

/// <summary>3D 场景地图与战斗 Actor（100% 归属 Game 节点，与 PlayerActor 永远同进程）</summary>
public sealed class MapActor : Actor<MapActorId, MapActorState>
{
    public MapActor(MapActorId actorId, MapActorState? actorState) : base(actorId, actorState)
    {
    }
}
