using Common.Db.Model;
using Common.Di;
using Common.Modules.Config;
using Game.Modules.Map;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;
using Rpc;

namespace Game.Modules.Growth.Manager;

/*
 功能：宠物、坐骑、翅膀、神器、时装、称号与成就养成体系管理器，在 PlayerActor 邮箱内执行养成结算并同步属性与外观至当前地图。
 */
public sealed class GrowthManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private MapService _mapService = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验宠物配置并执行解锁、出战/召回、升级或升星，重算同步属性与战力。
     */
    public async Task HandlePetActionAsync(PlayerActor playerActor, PetActionReq petReq)
    {
        // 1. 校验目标宠物成长配置是否存在且类型匹配
        var state = playerActor.MustState();
        var role = state.DbRole;
        var growthCfg = _mmoConfigModule.Tables.TbGrowthConfig.GetOrDefault(petReq.PetId);
        if (growthCfg is null || growthCfg.Kind != "PET")
        {
            _playerService.PushToPlayer(state, new PetActionResp { Code = ErrorCode.ErrConfigNotFound });
            return;
        }

        // 2. 按操作类型分支执行解锁、出战、召回、升级或升星及对应货币扣除
        var petDoc = role.Pets.FirstOrDefault(pet => pet.PetId == petReq.PetId);
        switch (petReq.ActionType)
        {
            case 1:
                if (petDoc is null)
                {
                    petDoc = new PetDoc { PetId = petReq.PetId, Level = 1, Star = 1, Deployed = role.Pets.Count == 0 };
                    role.Pets.Add(petDoc);
                }
                break;
            case 2:
                if (petDoc is null)
                {
                    _playerService.PushToPlayer(state, new PetActionResp { Code = ErrorCode.GrowthNotUnlocked });
                    return;
                }
                foreach (var other in role.Pets)
                {
                    other.Deployed = other.PetId == petReq.PetId;
                }
                break;
            case 3:
                if (petDoc is not null)
                {
                    petDoc.Deployed = false;
                }
                break;
            case 4:
                if (petDoc is null || petDoc.Level >= growthCfg.MaxLevel)
                {
                    _playerService.PushToPlayer(state, new PetActionResp { Code = ErrorCode.GrowthMaxLevel });
                    return;
                }
                if (!_playerService.TrySpendCurrency(role, CurrencyType.CurrencyGold, petDoc.Level * 300L))
                {
                    _playerService.PushToPlayer(state, new PetActionResp { Code = ErrorCode.CurrencyNotEnough });
                    return;
                }
                petDoc.Level++;
                break;
            case 5:
                if (petDoc is null || petDoc.Star >= 5)
                {
                    _playerService.PushToPlayer(state, new PetActionResp { Code = ErrorCode.GrowthMaxLevel });
                    return;
                }
                if (!_playerService.TrySpendCurrency(role, CurrencyType.CurrencyBindDiamond, petDoc.Star * 100L))
                {
                    _playerService.PushToPlayer(state, new PetActionResp { Code = ErrorCode.CurrencyNotEnough });
                    return;
                }
                petDoc.Star++;
                break;
        }

        // 3. 重算角色战斗属性、同步地图与货币并推送最新宠物状态
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        _playerService.PushCurrencyUpdate(state);
        _playerService.PushToPlayer(state, new PetActionResp
        {
            Code = ErrorCode.ErrOk,
            Pet = petDoc is not null ? _playerService.BuildPetProto(petDoc) : null,
            CombatPower = role.CombatPower
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）切换坐骑上下马、升阶或幻化，并通知当前地图校验与同步移动速度及外观。
     */
    public async Task HandleMountActionAsync(PlayerActor playerActor, MountActionReq mountReq)
    {
        // 1. 按操作类型分支执行上马校验、下马同步、坐骑升阶或外观切换
        var state = playerActor.MustState();
        var role = state.DbRole;
        switch (mountReq.ActionType)
        {
            case 1:
                if (state.CurrentMapInstanceId > 0L)
                {
                    var answer = await _mapService.CallMountToggleAsync(state.CurrentMapInstanceId, role.RoleId, mounted: true, role.MountId);
                    if (answer is not { Ok: true })
                    {
                        _playerService.PushToPlayer(state, new MountActionResp { Code = ErrorCode.MountForbiddenInMap });
                        return;
                    }
                }
                role.Mounted = true;
                break;
            case 2:
                role.Mounted = false;
                if (state.CurrentMapInstanceId > 0L)
                {
                    _mapService.PostMountToggle(state.CurrentMapInstanceId, role.RoleId, mounted: false, mountId: 0);
                }
                break;
            case 3:
                if (role.MountLevel >= 10)
                {
                    _playerService.PushToPlayer(state, new MountActionResp { Code = ErrorCode.GrowthMaxLevel });
                    return;
                }
                if (!_playerService.TrySpendCurrency(role, CurrencyType.CurrencyGold, role.MountLevel * 500L))
                {
                    _playerService.PushToPlayer(state, new MountActionResp { Code = ErrorCode.CurrencyNotEnough });
                    return;
                }
                role.MountLevel++;
                await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
                _playerService.PushCurrencyUpdate(state);
                break;
            case 4:
                if (mountReq.MountId > 0)
                {
                    role.MountId = mountReq.MountId;
                }
                break;
        }

        // 2. 标记脏数据并下发最新坐骑状态与战力
        state.Dirty = true;
        _playerService.PushToPlayer(state, new MountActionResp
        {
            Code = ErrorCode.ErrOk,
            MountId = role.MountId,
            MountLevel = role.MountLevel,
            Mounted = role.Mounted,
            CombatPower = role.CombatPower
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验翅膀满级与金币余额，提升翅膀阶数并重算同步角色属性与战力。
     */
    public async Task HandleWingUpgradeAsync(PlayerActor playerActor, WingUpgradeReq wingReq)
    {
        // 1. 校验翅膀阶数上限并扣除升级所需金币
        var state = playerActor.MustState();
        var role = state.DbRole;
        if (role.WingLevel >= 10)
        {
            _playerService.PushToPlayer(state, new WingUpgradeResp { Code = ErrorCode.GrowthMaxLevel });
            return;
        }
        if (!_playerService.TrySpendCurrency(role, CurrencyType.CurrencyGold, role.WingLevel * 600L))
        {
            _playerService.PushToPlayer(state, new WingUpgradeResp { Code = ErrorCode.CurrencyNotEnough });
            return;
        }

        // 2. 提升翅膀阶数，重算同步属性并推送货币与升阶结果
        role.WingLevel++;
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        _playerService.PushCurrencyUpdate(state);
        _playerService.PushToPlayer(state, new WingUpgradeResp
        {
            Code = ErrorCode.ErrOk,
            WingLevel = role.WingLevel,
            CombatPower = role.CombatPower
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验神器配置，执行绑定钻石升阶或切换当前装备神器，并重算同步角色属性。
     */
    public async Task HandleArtifactActionAsync(PlayerActor playerActor, ArtifactActionReq artifactReq)
    {
        // 1. 校验目标神器配置是否存在且类型正确
        var state = playerActor.MustState();
        var role = state.DbRole;
        var growthCfg = _mmoConfigModule.Tables.TbGrowthConfig.GetOrDefault(artifactReq.ArtifactId);
        if (growthCfg is null || growthCfg.Kind != "ARTIFACT")
        {
            _playerService.PushToPlayer(state, new ArtifactActionResp { Code = ErrorCode.ErrConfigNotFound });
            return;
        }

        // 2. 按操作类型执行神器升阶（ActionType == 1）或切换装备（ActionType == 2）
        var key = artifactReq.ArtifactId.ToString();
        role.ArtifactLevels.TryGetValue(key, out var currentLevel);
        if (artifactReq.ActionType == 1)
        {
            if (currentLevel >= growthCfg.MaxLevel)
            {
                _playerService.PushToPlayer(state, new ArtifactActionResp { Code = ErrorCode.GrowthMaxLevel });
                return;
            }
            if (!_playerService.TrySpendCurrency(role, CurrencyType.CurrencyBindDiamond, (currentLevel + 1) * 100L))
            {
                _playerService.PushToPlayer(state, new ArtifactActionResp { Code = ErrorCode.CurrencyNotEnough });
                return;
            }
            currentLevel++;
            role.ArtifactLevels[key] = currentLevel;
            if (role.ArtifactId == 0)
            {
                role.ArtifactId = artifactReq.ArtifactId;
            }
        }
        else if (artifactReq.ActionType == 2)
        {
            if (currentLevel <= 0)
            {
                _playerService.PushToPlayer(state, new ArtifactActionResp { Code = ErrorCode.GrowthNotUnlocked });
                return;
            }
            role.ArtifactId = artifactReq.ArtifactId;
        }

        // 3. 重算同步角色属性、推送货币变化并下发神器最新状态
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        _playerService.PushCurrencyUpdate(state);
        _playerService.PushToPlayer(state, new ArtifactActionResp
        {
            Code = ErrorCode.ErrOk,
            ArtifactId = role.ArtifactId,
            ArtifactLevel = currentLevel,
            CombatPower = role.CombatPower
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验并按需付费解锁时装，切换当前穿戴时装并重算同步角色属性。
     */
    public async Task HandleFashionEquipAsync(PlayerActor playerActor, FashionEquipReq fashionReq)
    {
        // 1. 穿戴非空时装时校验配置，若未解锁则校验扣费解锁条件
        var state = playerActor.MustState();
        var role = state.DbRole;
        if (fashionReq.FashionId > 0)
        {
            var growthCfg = _mmoConfigModule.Tables.TbGrowthConfig.GetOrDefault(fashionReq.FashionId);
            if (growthCfg is null || growthCfg.Kind != "FASHION")
            {
                _playerService.PushToPlayer(state, new FashionEquipResp { Code = ErrorCode.ErrConfigNotFound });
                return;
            }
            if (!role.UnlockedFashions.Contains(fashionReq.FashionId))
            {
                if (!fashionReq.Unlock || !_playerService.TrySpendCurrency(role, CurrencyType.CurrencyBindDiamond, growthCfg.CostBase))
                {
                    _playerService.PushToPlayer(state, new FashionEquipResp { Code = ErrorCode.CurrencyNotEnough });
                    return;
                }
                role.UnlockedFashions.Add(fashionReq.FashionId);
            }
        }

        // 2. 更新角色当前时装 ID，重算同步属性并推送货币与穿戴结果
        role.FashionId = fashionReq.FashionId;
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        _playerService.PushCurrencyUpdate(state);
        _playerService.PushToPlayer(state, new FashionEquipResp
        {
            Code = ErrorCode.ErrOk,
            FashionId = role.FashionId,
            CombatPower = role.CombatPower
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验已解锁称号状态并切换当前佩戴称号，重算同步角色属性与战力。
     */
    public async Task HandleTitleEquipAsync(PlayerActor playerActor, TitleEquipReq titleReq)
    {
        // 1. 若佩戴指定称号则校验其是否已处于已解锁集合中
        var state = playerActor.MustState();
        var role = state.DbRole;
        if (titleReq.TitleId > 0 && !role.UnlockedTitles.Contains(titleReq.TitleId))
        {
            _playerService.PushToPlayer(state, new TitleEquipResp { Code = ErrorCode.GrowthNotUnlocked });
            return;
        }

        // 2. 更新当前称号并重算同步角色属性与战力
        role.TitleId = titleReq.TitleId;
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        _playerService.PushToPlayer(state, new TitleEquipResp
        {
            Code = ErrorCode.ErrOk,
            TitleId = role.TitleId,
            CombatPower = role.CombatPower
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验成就可领取状态，发放绑定钻石奖励并同步刷新货币与红点。
     */
    public Task HandleAchievementClaimAsync(PlayerActor playerActor, AchievementClaimReq claimReq)
    {
        // 1. 校验目标成就是否处于已完成未领取状态（status == 1）
        var state = playerActor.MustState();
        var role = state.DbRole;
        var key = claimReq.AchievementId.ToString();
        if (!role.Achievements.TryGetValue(key, out var status) || status != 1)
        {
            _playerService.PushToPlayer(state, new AchievementClaimResp { Code = ErrorCode.ActivityAlreadyClaimed });
            return Task.CompletedTask;
        }

        // 2. 标记为已领取（status == 2），发放绑定钻石并刷新货币与红点
        role.Achievements[key] = 2;
        _playerService.AddCurrency(role, CurrencyType.CurrencyBindDiamond, 150L);
        state.Dirty = true;
        _playerService.PushCurrencyUpdate(state);
        _playerService.PushRedPoints(state);

        // 3. 组装奖励明细并推送领取回执
        var resp = new AchievementClaimResp { Code = ErrorCode.ErrOk, AchievementId = claimReq.AchievementId };
        resp.Rewards.Add(new IntPair { Key = -(int)CurrencyType.CurrencyBindDiamond, Value = 150L });
        _playerService.PushToPlayer(state, resp);
        return Task.CompletedTask;
    }
}
