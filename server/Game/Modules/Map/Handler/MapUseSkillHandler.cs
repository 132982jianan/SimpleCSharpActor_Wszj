using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>释放技能处理器</summary>
public sealed class MapUseSkillHandler : IPlayerRequestHandler<MapUseSkillReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapUseSkillReq mapUseSkillReq)
    {
        return _mapService.HandleMapUseSkillReqAsync(playerActor, mapUseSkillReq);
    }
}