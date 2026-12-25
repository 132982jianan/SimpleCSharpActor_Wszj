using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>切换野外 PK 模式处理器</summary>
public sealed class MapSetPkModeHandler : IPlayerRequestHandler<MapSetPkModeReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapSetPkModeReq mapSetPkModeReq)
    {
        return _mapService.HandleMapSetPkModeReqAsync(playerActor, mapSetPkModeReq);
    }
}