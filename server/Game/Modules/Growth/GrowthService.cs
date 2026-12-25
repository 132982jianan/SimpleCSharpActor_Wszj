using Common.Di;
using Common.Service;
using Game.Modules.Growth.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Growth;

/*
 功能：宠物、坐骑、翅膀、神器、时装、称号与成就养成对外唯一服务入口，统一将养成请求委托至 GrowthManager 编排。
 */
public sealed class GrowthService : IService
{
    [Inject] private GrowthManager _growthManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）处理宠物解锁、出战/召回、升级与升星并同步角色属性。
     */
    public Task HandlePetActionAsync(PlayerActor playerActor, PetActionReq req)
    {
        return _growthManager.HandlePetActionAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）切换坐骑上下马、升阶或幻化并通知当前地图同步移动速度与外观。
     */
    public Task HandleMountActionAsync(PlayerActor playerActor, MountActionReq req)
    {
        return _growthManager.HandleMountActionAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）消耗金币升阶翅膀并同步角色属性与战力。
     */
    public Task HandleWingUpgradeAsync(PlayerActor playerActor, WingUpgradeReq req)
    {
        return _growthManager.HandleWingUpgradeAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）执行神器升阶或装配切换并同步角色属性。
     */
    public Task HandleArtifactActionAsync(PlayerActor playerActor, ArtifactActionReq req)
    {
        return _growthManager.HandleArtifactActionAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）解锁或穿脱时装外观并同步角色属性。
     */
    public Task HandleFashionEquipAsync(PlayerActor playerActor, FashionEquipReq req)
    {
        return _growthManager.HandleFashionEquipAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）切换已解锁称号并同步角色属性与外观。
     */
    public Task HandleTitleEquipAsync(PlayerActor playerActor, TitleEquipReq req)
    {
        return _growthManager.HandleTitleEquipAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）领取已达成的成就奖励并刷新红点与货币。
     */
    public Task HandleAchievementClaimAsync(PlayerActor playerActor, AchievementClaimReq req)
    {
        return _growthManager.HandleAchievementClaimAsync(playerActor, req);
    }
}
