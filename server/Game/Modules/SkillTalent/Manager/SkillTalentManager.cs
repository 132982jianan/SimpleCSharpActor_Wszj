using Common.Di;
using Common.Modules.Config;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.SkillTalent.Manager;

/*
 功能：技能升级、快捷栏装配、被动开关与职业天赋加点洗点管理器，在 PlayerActor 邮箱内串行维护技能栏与天赋树状态。
 */
public sealed class SkillTalentManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private PlayerService _playerService = null!;

    /*
     功能：（Game.PlayerActor 邮箱内）校验技能已学习状态与金币余额，提升技能等级并同步货币与升级回执。
     */
    public Task HandleSkillUpgradeAsync(PlayerActor playerActor, SkillUpgradeReq upgradeReq)
    {
        // 1. 校验目标技能是否已学习
        var state = playerActor.MustState();
        var skillSlot = state.DbRole.Skills.FirstOrDefault(skill => skill.SkillId == upgradeReq.SkillId);
        if (skillSlot is null)
        {
            _playerService.PushToPlayer(state, new SkillUpgradeResp { Code = ErrorCode.CombatSkillNotLearned });
            return Task.CompletedTask;
        }

        // 2. 计算并扣除升级所需金币
        var costGold = skillSlot.Level * 300L;
        if (!_playerService.TrySpendCurrency(state.DbRole, CurrencyType.CurrencyGold, costGold))
        {
            _playerService.PushToPlayer(state, new SkillUpgradeResp { Code = ErrorCode.CurrencyNotEnough });
            return Task.CompletedTask;
        }

        // 3. 提升技能等级、标记脏数据并推送货币与技能升级响应
        skillSlot.Level++;
        state.Dirty = true;
        _playerService.PushCurrencyUpdate(state);
        _playerService.PushToPlayer(state, new SkillUpgradeResp
        {
            Code = ErrorCode.ErrOk,
            SkillId = skillSlot.SkillId,
            NewLevel = skillSlot.Level
        });
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验已学习技能，清空目标快捷栏原占用映射后更新快捷栏配置并下发最新技能列表。
     */
    public Task HandleSkillEquipSlotAsync(PlayerActor playerActor, SkillEquipSlotReq equipReq)
    {
        // 1. 校验目标技能是否已学习
        var state = playerActor.MustState();
        var skillSlot = state.DbRole.Skills.FirstOrDefault(skill => skill.SkillId == equipReq.SkillId);
        if (skillSlot is null)
        {
            _playerService.PushToPlayer(state, new SkillEquipSlotResp { Code = ErrorCode.CombatSkillNotLearned });
            return Task.CompletedTask;
        }

        // 2. 规范化快捷栏位号（0~6），解除该栏位原技能绑定并装配目标技能
        var targetSlot = Math.Clamp(equipReq.ShortcutSlot, 0, 6);
        if (targetSlot > 0)
        {
            foreach (var otherSkill in state.DbRole.Skills)
            {
                if (otherSkill.ShortcutSlot == targetSlot)
                {
                    otherSkill.ShortcutSlot = 0;
                }
            }
        }
        skillSlot.ShortcutSlot = targetSlot;
        state.Dirty = true;

        // 3. 组装完整技能槽位列表并推送给客户端
        var response = new SkillEquipSlotResp { Code = ErrorCode.ErrOk };
        foreach (var skill in state.DbRole.Skills)
        {
            response.Skills.Add(_playerService.BuildSkillSlotProto(skill));
        }
        _playerService.PushToPlayer(state, response);
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验已学习技能并切换其被动效果启用状态，随后下发切换回执。
     */
    public Task HandleSkillTogglePassiveAsync(PlayerActor playerActor, SkillTogglePassiveReq toggleReq)
    {
        // 1. 校验目标技能是否已学习
        var state = playerActor.MustState();
        var skillSlot = state.DbRole.Skills.FirstOrDefault(skill => skill.SkillId == toggleReq.SkillId);
        if (skillSlot is null)
        {
            _playerService.PushToPlayer(state, new SkillTogglePassiveResp { Code = ErrorCode.CombatSkillNotLearned });
            return Task.CompletedTask;
        }

        // 2. 更新被动开关状态、标记脏数据并回执客户端
        skillSlot.PassiveEnabled = toggleReq.Enabled;
        state.Dirty = true;
        _playerService.PushToPlayer(state, new SkillTogglePassiveResp
        {
            Code = ErrorCode.ErrOk,
            SkillId = skillSlot.SkillId,
            Enabled = skillSlot.PassiveEnabled
        });
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验职业天赋配置、剩余点数与等级上限，消耗 1 点天赋升级并重算同步角色属性与红点。
     */
    public async Task HandleTalentAllocateAsync(PlayerActor playerActor, TalentAllocateReq allocateReq)
    {
        // 1. 校验天赋配置与职业归属及剩余天赋点是否充足
        var state = playerActor.MustState();
        var role = state.DbRole;
        var talentCfg = _mmoConfigModule.Tables.TbTalentConfig.GetOrDefault(allocateReq.TalentId);
        if (talentCfg is null || talentCfg.Profession != role.Profession)
        {
            _playerService.PushToPlayer(state, new TalentAllocateResp { Code = ErrorCode.ErrConfigNotFound });
            return;
        }
        if (role.TalentPoints <= 0)
        {
            _playerService.PushToPlayer(state, new TalentAllocateResp { Code = ErrorCode.CombatTalentPointNotEnough });
            return;
        }

        // 2. 校验目标天赋当前等级是否已达配置上限
        var key = allocateReq.TalentId.ToString();
        role.Talents.TryGetValue(key, out var currentRank);
        if (currentRank >= talentCfg.MaxRank)
        {
            _playerService.PushToPlayer(state, new TalentAllocateResp { Code = ErrorCode.GrowthMaxLevel });
            return;
        }

        // 3. 扣除天赋点、提升天赋等级，重算同步属性与红点并下发结果
        role.TalentPoints--;
        role.Talents[key] = currentRank + 1;
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        _playerService.PushRedPoints(state);
        _playerService.PushToPlayer(state, new TalentAllocateResp
        {
            Code = ErrorCode.ErrOk,
            TalentId = allocateReq.TalentId,
            NewRank = currentRank + 1,
            RemainPoints = role.TalentPoints
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）清空全部已分配职业天赋并全额返还天赋点，重算同步角色属性与红点。
     */
    public async Task HandleTalentResetAsync(PlayerActor playerActor, TalentResetReq resetReq)
    {
        // 1. 统计已消耗天赋点、清空天赋映射并全额返还剩余天赋点
        var state = playerActor.MustState();
        var role = state.DbRole;
        var refundedPoints = role.Talents.Values.Sum();
        role.Talents.Clear();
        role.TalentPoints += refundedPoints;

        // 2. 重算同步角色属性、刷新红点并推送洗点回执
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        _playerService.PushRedPoints(state);
        _playerService.PushToPlayer(state, new TalentResetResp
        {
            Code = ErrorCode.ErrOk,
            RemainPoints = role.TalentPoints
        });
    }
}
