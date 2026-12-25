using Common.Di;
using Game.ClientMessage;
using Game.Modules.SkillTalent;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.SkillTalent.Handler;

/// <summary>职业天赋洗点处理器</summary>
public sealed class TalentResetHandler : IPlayerRequestHandler<TalentResetReq>
{
    [Inject] private SkillTalentService _skillTalentService = null!;

    public Task HandleAsync(PlayerActor playerActor, TalentResetReq talentResetReq)
    {
        return _skillTalentService.HandleTalentResetAsync(playerActor, talentResetReq);
    }
}