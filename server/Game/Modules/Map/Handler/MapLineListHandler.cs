using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>查询当前地图分线列表处理器</summary>
public sealed class MapLineListHandler : IPlayerRequestHandler<MapLineListReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapLineListReq mapLineListReq)
    {
        return _mapService.HandleMapLineListReqAsync(playerActor, mapLineListReq);
    }
}