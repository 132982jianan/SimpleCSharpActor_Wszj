using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>拾取地面掉落物处理器</summary>
public sealed class MapPickItemHandler : IPlayerRequestHandler<MapPickItemReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapPickItemReq mapPickItemReq)
    {
        return _mapService.HandleMapPickItemReqAsync(playerActor, mapPickItemReq);
    }
}