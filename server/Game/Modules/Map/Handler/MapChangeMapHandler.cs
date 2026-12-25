using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>传送阵或跨服切图处理器</summary>
public sealed class MapChangeMapHandler : IPlayerRequestHandler<MapChangeMapReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapChangeMapReq mapChangeMapReq)
    {
        return _mapService.HandleMapChangeMapReqAsync(playerActor, mapChangeMapReq);
    }
}