using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>查看目标玩家详情处理器</summary>
public sealed class MapInspectPlayerHandler : IPlayerRequestHandler<MapInspectPlayerReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapInspectPlayerReq mapInspectPlayerReq)
    {
        return _mapService.HandleMapInspectPlayerReqAsync(playerActor, mapInspectPlayerReq);
    }
}