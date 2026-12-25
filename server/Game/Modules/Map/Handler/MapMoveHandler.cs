using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>3D 移动同步处理器</summary>
public sealed class MapMoveHandler : IPlayerRequestHandler<MapMoveReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapMoveReq mapMoveReq)
    {
        return _mapService.HandleMapMoveReqAsync(playerActor, mapMoveReq);
    }
}