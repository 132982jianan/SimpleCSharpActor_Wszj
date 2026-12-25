using Common.Di;
using Common.Service;
using Game.Modules.BagEquip.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.BagEquip;

/*
 功能：背包道具与装备养成对外唯一服务入口，将玩家背包及装备操作统一委托至 BagEquipManager 处理。
 */
public sealed class BagEquipService : IService
{
    [Inject] private BagEquipManager _bagEquipManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内）整理背包道具排序并刷新槽位。
     */
    public Task HandleBagSortAsync(PlayerActor playerActor, BagSortReq req)
    {
        return _bagEquipManager.HandleBagSortAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 / 可选 -> Game.MapActor）使用背包消耗品并结算对应效果。
     */
    public Task HandleBagUseItemAsync(PlayerActor playerActor, BagUseItemReq req)
    {
        return _bagEquipManager.HandleBagUseItemAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）丢弃背包道具并在当前地图生成掉落物。
     */
    public Task HandleBagDropItemAsync(PlayerActor playerActor, BagDropItemReq req)
    {
        return _bagEquipManager.HandleBagDropItemAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）销毁指定背包道具。
     */
    public Task HandleBagDeleteItemAsync(PlayerActor playerActor, BagDeleteItemReq req)
    {
        return _bagEquipManager.HandleBagDeleteItemAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）穿戴或卸下指定槽位装备并同步角色属性。
     */
    public Task HandleEquipWearAsync(PlayerActor playerActor, EquipWearReq req)
    {
        return _bagEquipManager.HandleEquipWearAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验材料与金币，执行装备强化并同步战力与榜单。
     */
    public Task HandleEquipEnhanceAsync(PlayerActor playerActor, EquipEnhanceReq req)
    {
        return _bagEquipManager.HandleEquipEnhanceAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验精炼材料，执行装备精炼并同步角色属性。
     */
    public Task HandleEquipRefineAsync(PlayerActor playerActor, EquipRefineReq req)
    {
        return _bagEquipManager.HandleEquipRefineAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）执行装备孔位宝石镶嵌或卸下并同步角色属性。
     */
    public Task HandleEquipGemInlayAsync(PlayerActor playerActor, EquipGemInlayReq req)
    {
        return _bagEquipManager.HandleEquipGemInlayAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）批量分解背包装备并返还强化材料。
     */
    public Task HandleEquipDecomposeAsync(PlayerActor playerActor, EquipDecomposeReq req)
    {
        return _bagEquipManager.HandleEquipDecomposeAsync(playerActor, req);
    }
}
