using Common.Di;
using Game.ClientMessage;
using Game.Modules.SkillTalent;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.SkillTalent.Handler;

/// <summary>技能升级处理器</summary>
public sealed class SkillUpgradeHandler : IPlayerRequestHandler<SkillUpgradeReq>
{
    [Inject] private SkillTalentService _skillTalentService = null!;

    public Task HandleAsync(PlayerActor playerActor, SkillUpgradeReq skillUpgradeReq)
    {
        return _skillTalentService.HandleSkillUpgradeAsync(playerActor, skillUpgradeReq);
    }
}