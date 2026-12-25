using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>切换地图分线处理器</summary>
public sealed class MapSwitchLineHandler : IPlayerRequestHandler<MapSwitchLineReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapSwitchLineReq mapSwitchLineReq)
    {
        return _mapService.HandleMapSwitchLineReqAsync(playerActor, mapSwitchLineReq);
    }
}