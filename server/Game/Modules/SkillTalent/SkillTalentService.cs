using Common.Di;
using Common.Service;
using Game.Modules.Player.Actor;
using Game.Modules.SkillTalent.Manager;
using Proto;

namespace Game.Modules.SkillTalent;

/*
 功能：技能与职业天赋对外唯一服务入口，统一将技能升级/装配/被动开关与天赋加点/洗点请求委托至 SkillTalentManager 处理。
 */
public sealed class SkillTalentService : IService
{
    [Inject] private SkillTalentManager _skillTalentManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内）校验金币消耗并提升指定已学习技能等级。
     */
    public Task HandleSkillUpgradeAsync(PlayerActor playerActor, SkillUpgradeReq req)
    {
        return _skillTalentManager.HandleSkillUpgradeAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）将已学习技能装配至指定快捷栏位。
     */
    public Task HandleSkillEquipSlotAsync(PlayerActor playerActor, SkillEquipSlotReq req)
    {
        return _skillTalentManager.HandleSkillEquipSlotAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）切换已学习被动技能的开关状态。
     */
    public Task HandleSkillTogglePassiveAsync(PlayerActor playerActor, SkillTogglePassiveReq req)
    {
        return _skillTalentManager.HandleSkillTogglePassiveAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）消耗天赋点升级指定职业天赋并同步角色属性。
     */
    public Task HandleTalentAllocateAsync(PlayerActor playerActor, TalentAllocateReq req)
    {
        return _skillTalentManager.HandleTalentAllocateAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）重置全部职业天赋并返还天赋点，同时重算同步角色属性。
     */
    public Task HandleTalentResetAsync(PlayerActor playerActor, TalentResetReq req)
    {
        return _skillTalentManager.HandleTalentResetAsync(playerActor, req);
    }
}
