using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>动作翻滚闪避处理器</summary>
public sealed class MapDodgeRollHandler : IPlayerRequestHandler<MapDodgeRollReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapDodgeRollReq mapDodgeRollReq)
    {
        return _mapService.HandleMapDodgeRollReqAsync(playerActor, mapDodgeRollReq);
    }
}