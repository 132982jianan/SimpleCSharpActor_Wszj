using Common.Di;
using Game.ClientMessage;
using Game.Modules.SkillTalent;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.SkillTalent.Handler;

/// <summary>被动或光环开关处理器</summary>
public sealed class SkillTogglePassiveHandler : IPlayerRequestHandler<SkillTogglePassiveReq>
{
    [Inject] private SkillTalentService _skillTalentService = null!;

    public Task HandleAsync(PlayerActor playerActor, SkillTogglePassiveReq skillTogglePassiveReq)
    {
        return _skillTalentService.HandleSkillTogglePassiveAsync(playerActor, skillTogglePassiveReq);
    }
}