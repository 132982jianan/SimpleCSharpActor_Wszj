using Common.Actor;
using Game.Modules.Map.Engine;

namespace Game.Modules.Map.Actor;

/// <summary>MapActor 独占的 3D 场景与战斗引擎状态</summary>
public sealed class MapActorState : IActorState
{
    public MapWorldEngine Engine { get; }

    public MapActorState(MapWorldEngine engine)
    {
        Engine = engine;
    }
}
