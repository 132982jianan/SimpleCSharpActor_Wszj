using Common.Di;
using Game.ClientMessage;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Map.Handler;

/// <summary>取消前摇或引导技能处理器</summary>
public sealed class MapInterruptSkillHandler : IPlayerRequestHandler<MapInterruptSkillReq>
{
    [Inject] private MapService _mapService = null!;

    public Task HandleAsync(PlayerActor playerActor, MapInterruptSkillReq mapInterruptSkillReq)
    {
        return _mapService.HandleMapInterruptSkillReqAsync(playerActor, mapInterruptSkillReq);
    }
}