using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>进入 3D 地图获取首帧 AOI 快照处理器</summary>
public sealed class MapEnterHandler : IPlayerRequestHandler<MapEnterReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapEnterReq mapEnterReq)
    {
        return _mapService.HandleMapEnterReqAsync(playerActor, mapEnterReq);
    }
}