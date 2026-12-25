using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>角色死亡复活处理器</summary>
public sealed class MapRespawnHandler : IPlayerRequestHandler<MapRespawnReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapRespawnReq mapRespawnReq)
    {
        return _mapService.HandleMapRespawnReqAsync(playerActor, mapRespawnReq);
    }
}