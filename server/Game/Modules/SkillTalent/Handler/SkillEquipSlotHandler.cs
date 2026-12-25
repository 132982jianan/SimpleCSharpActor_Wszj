using Common.Di;
using Game.ClientMessage;
using Game.Modules.SkillTalent;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.SkillTalent.Handler;

/// <summary>快捷技能栏装配处理器</summary>
public sealed class SkillEquipSlotHandler : IPlayerRequestHandler<SkillEquipSlotReq>
{
    [Inject] private SkillTalentService _skillTalentService = null!;

    public Task HandleAsync(PlayerActor playerActor, SkillEquipSlotReq skillEquipSlotReq)
    {
        return _skillTalentService.HandleSkillEquipSlotAsync(playerActor, skillEquipSlotReq);
    }
}