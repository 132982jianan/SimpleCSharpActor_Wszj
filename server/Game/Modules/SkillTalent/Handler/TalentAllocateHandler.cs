using Common.Di;
using Game.ClientMessage;
using Game.Modules.SkillTalent;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.SkillTalent.Handler;

/// <summary>职业天赋加点处理器</summary>
public sealed class TalentAllocateHandler : IPlayerRequestHandler<TalentAllocateReq>
{
    [Inject] private SkillTalentService _skillTalentService = null!;

    public Task HandleAsync(PlayerActor playerActor, TalentAllocateReq talentAllocateReq)
    {
        return _skillTalentService.HandleTalentAllocateAsync(playerActor, talentAllocateReq);
    }
}