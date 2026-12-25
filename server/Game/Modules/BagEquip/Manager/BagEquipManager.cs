using Common.Db.Model;
using Common.Di;
using Common.Modules.Config;
using Common.Modules.Event;
using Game.Modules.Event;
using Game.Modules.Map;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;
using Rpc;

namespace Game.Modules.BagEquip.Manager;

/*
 功能：背包整理、道具使用/丢弃/销毁与装备穿脱/强化/精炼/宝石镶嵌/分解管理器，在 Game.PlayerActor 邮箱内串行维护背包与装备状态。
 */
public sealed class BagEquipManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private MapService _mapService = null!;
    [Inject] private EventService _eventService = null!;

    /*
     功能：（Game.PlayerActor 邮箱内）按道具 ID 与品质对背包道具排序、重排槽位并下发完整背包列表。
     */
    public Task HandleBagSortAsync(PlayerActor playerActor, BagSortReq sortReq)
    {
        // 1. 按 ItemId 升序、品质降序对背包道具进行排序并重编槽位下标
        var state = playerActor.MustState();
        state.DbRole.BagItems.Sort((leftItem, rightItem) =>
        {
            var cmp = leftItem.ItemId.CompareTo(rightItem.ItemId);
            return cmp != 0 ? cmp : rightItem.Quality.CompareTo(leftItem.Quality);
        });
        for (var index = 0; index < state.DbRole.BagItems.Count; index++)
        {
            state.DbRole.BagItems[index].BagSlot = index;
        }
        state.Dirty = true;

        // 2. 组装整理后的背包快照并推送给客户端
        var response = new BagSortResp { Code = ErrorCode.ErrOk };
        foreach (var item in state.DbRole.BagItems)
        {
            response.Items.Add(_playerService.BuildItemProto(item));
        }
        _playerService.PushToPlayer(state, response);
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内 / 可选 -> Game.MapActor）校验并消耗背包可用道具，按配置执行回血、回蓝、加经验或向当前地图施加 Buff。
     */
    public async Task HandleBagUseItemAsync(PlayerActor playerActor, BagUseItemReq useReq)
    {
        // 1. 校验背包道具存在性、数量及配置是否支持主动使用
        var state = playerActor.MustState();
        var itemDoc = state.DbRole.BagItems.FirstOrDefault(item => item.Uid == useReq.ItemUid);
        var useCount = Math.Max(1, useReq.Count);
        if (itemDoc is null || itemDoc.Count < useCount)
        {
            _playerService.PushToPlayer(state, new BagUseItemResp { Code = ErrorCode.ItemNotFound });
            return;
        }
        var itemCfg = _mmoConfigModule.Tables.TbItemConfig.GetOrDefault(itemDoc.ItemId);
        if (itemCfg is null || itemCfg.UseEffectType <= 0)
        {
            _playerService.PushToPlayer(state, new BagUseItemResp { Code = ErrorCode.ItemNotUsable });
            return;
        }

        // 2. 扣除背包道具并按 UseEffectType 执行对应的道具使用效果
        ConsumeBagItem(state, itemDoc, useCount);
        var response = new BagUseItemResp { Code = ErrorCode.ErrOk, ItemUid = useReq.ItemUid };
        switch (itemCfg.UseEffectType)
        {
            case 1:
                state.DbRole.Hp = Math.Min(state.DbRole.MaxHp, state.DbRole.Hp + itemCfg.UseParam * useCount);
                response.Gained.Add(new IntPair { Key = 1, Value = itemCfg.UseParam * useCount });
                break;
            case 2:
                state.DbRole.Mp = Math.Min(state.DbRole.MaxMp, state.DbRole.Mp + itemCfg.UseParam * useCount);
                response.Gained.Add(new IntPair { Key = 2, Value = itemCfg.UseParam * useCount });
                break;
            case 3:
                await _playerService.AddExperienceAsync(playerActor, (long)itemCfg.UseParam * useCount);
                response.Gained.Add(new IntPair { Key = 3, Value = (long)itemCfg.UseParam * useCount });
                break;
            case 4:
                if (state.CurrentMapInstanceId > 0L)
                {
                    _mapService.PostGmAddBuff(state.CurrentMapInstanceId, state.DbRole.RoleId, itemCfg.UseParam);
                }
                if (!state.DbRole.SavedBuffIds.Contains(itemCfg.UseParam))
                {
                    state.DbRole.SavedBuffIds.Add(itemCfg.UseParam);
                }
                break;
        }

        // 3. 下发道具使用结果回包
        _playerService.PushToPlayer(state, response);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验并扣除背包道具，随后通知当前所在地图生成地面掉落物。
     */
    public Task HandleBagDropItemAsync(PlayerActor playerActor, BagDropItemReq dropReq)
    {
        // 1. 校验待丢弃道具与数量是否满足条件
        var state = playerActor.MustState();
        var itemDoc = state.DbRole.BagItems.FirstOrDefault(item => item.Uid == dropReq.ItemUid);
        var dropCount = Math.Max(1, dropReq.Count);
        if (itemDoc is null || itemDoc.Count < dropCount)
        {
            _playerService.PushToPlayer(state, new BagDropItemResp { Code = ErrorCode.ItemNotFound });
            return Task.CompletedTask;
        }

        // 2. 扣除背包道具并向当前 MapActor 投递掉落物生成消息
        var droppedItemId = itemDoc.ItemId;
        ConsumeBagItem(state, itemDoc, dropCount);
        if (state.CurrentMapInstanceId > 0L)
        {
            _mapService.PostDropItem(state.CurrentMapInstanceId, state.DbRole.RoleId, droppedItemId, dropCount);
        }

        // 3. 推送丢弃成功回执
        _playerService.PushToPlayer(state, new BagDropItemResp { Code = ErrorCode.ErrOk, ItemUid = dropReq.ItemUid });
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验并销毁背包中指定数量的道具。
     */
    public Task HandleBagDeleteItemAsync(PlayerActor playerActor, BagDeleteItemReq deleteReq)
    {
        // 1. 校验待销毁道具是否存在且数量足够
        var state = playerActor.MustState();
        var itemDoc = state.DbRole.BagItems.FirstOrDefault(item => item.Uid == deleteReq.ItemUid);
        var deleteCount = Math.Max(1, deleteReq.Count);
        if (itemDoc is null || itemDoc.Count < deleteCount)
        {
            _playerService.PushToPlayer(state, new BagDeleteItemResp { Code = ErrorCode.ItemNotFound });
            return Task.CompletedTask;
        }

        // 2. 扣除背包道具并下发销毁成功回包
        ConsumeBagItem(state, itemDoc, deleteCount);
        _playerService.PushToPlayer(state, new BagDeleteItemResp { Code = ErrorCode.ErrOk, ItemUid = deleteReq.ItemUid });
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）穿戴或卸下装备槽位道具，重算角色属性并同步至当前地图与榜单。
     */
    public async Task HandleEquipWearAsync(PlayerActor playerActor, EquipWearReq wearReq)
    {
        // 1. 定位目标装备槽位并根据 ItemUid 区分卸下或穿戴分支
        var state = playerActor.MustState();
        var role = state.DbRole;
        var slotDoc = GetOrCreateEquipSlot(role, Math.Clamp(wearReq.Slot, 1, 5));

        if (wearReq.ItemUid == 0L)
        {
            // 2a. 卸下当前槽位装备并放回背包
            if (slotDoc.Equip is not null)
            {
                role.BagItems.Add(slotDoc.Equip);
                slotDoc.Equip = null;
            }
        }
        else
        {
            // 2b. 校验背包装备与职业限制，替换目标槽位装备并将旧装备退回背包
            var bagItem = role.BagItems.FirstOrDefault(item => item.Uid == wearReq.ItemUid);
            if (bagItem is null)
            {
                _playerService.PushToPlayer(state, new EquipWearResp { Code = ErrorCode.ItemNotFound });
                return;
            }
            var equipCfg = _mmoConfigModule.Tables.TbEquipConfig.GetOrDefault(bagItem.ItemId);
            if (equipCfg is null || (equipCfg.Profession > 0 && equipCfg.Profession != role.Profession))
            {
                _playerService.PushToPlayer(state, new EquipWearResp { Code = ErrorCode.EquipSlotInvalid });
                return;
            }
            slotDoc = GetOrCreateEquipSlot(role, equipCfg.Slot);
            role.BagItems.Remove(bagItem);
            if (slotDoc.Equip is not null)
            {
                role.BagItems.Add(slotDoc.Equip);
            }
            slotDoc.Equip = bagItem;
        }

        // 3. 重算角色战斗属性、同步至地图与榜单并下发穿脱结果
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        _playerService.PushToPlayer(state, new EquipWearResp
        {
            Code = ErrorCode.ErrOk,
            SlotData = _playerService.BuildEquipSlotProto(slotDoc),
            CombatPower = role.CombatPower
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验背包强化石与金币，执行装备槽位强化、同步战力与榜单并发布装备强化事件。
     */
    public async Task HandleEquipEnhanceAsync(PlayerActor playerActor, EquipEnhanceReq enhanceReq)
    {
        // 1. 定位装备槽位并计算当前强化等级所需强化石与金币
        var state = playerActor.MustState();
        var role = state.DbRole;
        var slotDoc = GetOrCreateEquipSlot(role, Math.Clamp(enhanceReq.Slot, 1, 5));
        var needStones = Math.Max(1, slotDoc.EnhanceLevel + 1);
        var needGold = (slotDoc.EnhanceLevel + 1) * 200L;

        // 2. 校验并扣除强化石与金币，不足时直接返回错误码
        if (!TryConsumeMaterialById(state, 2001, needStones) || !_playerService.TrySpendCurrency(role, CurrencyType.CurrencyGold, needGold))
        {
            _playerService.PushToPlayer(state, new EquipEnhanceResp { Code = ErrorCode.CurrencyNotEnough });
            return;
        }

        // 3. 提升强化等级，重算同步属性、发布任务事件并推送货币与强化结果
        slotDoc.EnhanceLevel++;
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        await _eventService.PublishAsync(new PlayerEquipEnhancedEvent(playerActor, slotDoc.Slot, slotDoc.EnhanceLevel));
        _playerService.PushCurrencyUpdate(state);
        _playerService.PushToPlayer(state, new EquipEnhanceResp
        {
            Code = ErrorCode.ErrOk,
            Slot = slotDoc.Slot,
            NewEnhanceLevel = slotDoc.EnhanceLevel,
            CombatPower = role.CombatPower
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验已穿戴装备与精炼水晶，提升装备精炼等级并同步角色属性与战力。
     */
    public async Task HandleEquipRefineAsync(PlayerActor playerActor, EquipRefineReq refineReq)
    {
        // 1. 校验目标槽位是否已穿戴装备
        var state = playerActor.MustState();
        var role = state.DbRole;
        var slotDoc = GetOrCreateEquipSlot(role, Math.Clamp(refineReq.Slot, 1, 5));
        if (slotDoc.Equip is null)
        {
            _playerService.PushToPlayer(state, new EquipRefineResp { Code = ErrorCode.EquipSlotInvalid });
            return;
        }

        // 2. 校验并消耗精炼水晶材料
        var needCrystals = Math.Max(1, slotDoc.Equip.RefineLevel + 1);
        if (!TryConsumeMaterialById(state, 2002, needCrystals))
        {
            _playerService.PushToPlayer(state, new EquipRefineResp { Code = ErrorCode.ItemNotFound });
            return;
        }

        // 3. 提升精炼等级，重算同步属性并下发回包
        slotDoc.Equip.RefineLevel++;
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        _playerService.PushToPlayer(state, new EquipRefineResp
        {
            Code = ErrorCode.ErrOk,
            Slot = slotDoc.Slot,
            NewRefineLevel = slotDoc.Equip.RefineLevel,
            CombatPower = role.CombatPower
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）在装备槽位孔位执行宝石镶嵌、替换或卸下，返还旧宝石并同步角色属性。
     */
    public async Task HandleEquipGemInlayAsync(PlayerActor playerActor, EquipGemInlayReq inlayReq)
    {
        // 1. 初始化装备槽位的 3 个宝石孔位并读取原孔位宝石
        var state = playerActor.MustState();
        var role = state.DbRole;
        var slotDoc = GetOrCreateEquipSlot(role, Math.Clamp(inlayReq.Slot, 1, 5));
        var holeIndex = Math.Clamp(inlayReq.HoleIndex, 0, 2);
        while (slotDoc.GemIds.Count < 3)
        {
            slotDoc.GemIds.Add(0);
        }

        // 2. 按 GemItemUid 执行卸下或校验消耗新宝石并返还旧宝石
        var oldGemId = slotDoc.GemIds[holeIndex];
        if (inlayReq.GemItemUid == 0L)
        {
            slotDoc.GemIds[holeIndex] = 0;
            if (oldGemId > 0)
            {
                await _playerService.AddItemToBagAsync(state, oldGemId, 1, bound: false);
            }
        }
        else
        {
            var gemDoc = role.BagItems.FirstOrDefault(item => item.Uid == inlayReq.GemItemUid);
            var gemCfg = gemDoc is not null ? _mmoConfigModule.Tables.TbItemConfig.GetOrDefault(gemDoc.ItemId) : null;
            if (gemDoc is null || gemCfg is null || gemCfg.Category != 3)
            {
                _playerService.PushToPlayer(state, new EquipGemInlayResp { Code = ErrorCode.ItemNotFound });
                return;
            }
            ConsumeBagItem(state, gemDoc, 1);
            slotDoc.GemIds[holeIndex] = gemCfg.ItemId;
            if (oldGemId > 0)
            {
                await _playerService.AddItemToBagAsync(state, oldGemId, 1, bound: false);
            }
        }

        // 3. 重算同步角色属性并推送最新装备槽位数据
        await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
        _playerService.PushToPlayer(state, new EquipGemInlayResp
        {
            Code = ErrorCode.ErrOk,
            SlotData = _playerService.BuildEquipSlotProto(slotDoc),
            CombatPower = role.CombatPower
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内）批量校验并分解背包装备，按装备品质折算并发放强化石材料。
     */
    public async Task HandleEquipDecomposeAsync(PlayerActor playerActor, EquipDecomposeReq decomposeReq)
    {
        // 1. 遍历待分解装备列表，逐件校验配置、扣除道具并累加产出强化石数量
        var state = playerActor.MustState();
        var totalStones = 0;
        foreach (var itemUid in decomposeReq.ItemUids)
        {
            var itemDoc = state.DbRole.BagItems.FirstOrDefault(item => item.Uid == itemUid);
            if (itemDoc is null || _mmoConfigModule.Tables.TbEquipConfig.GetOrDefault(itemDoc.ItemId) is null)
            {
                continue;
            }
            totalStones += Math.Max(1, itemDoc.Quality * 2);
            ConsumeBagItem(state, itemDoc, 1);
        }

        // 2. 发放总计强化石至背包并下发分解回执
        var response = new EquipDecomposeResp { Code = ErrorCode.ErrOk };
        if (totalStones > 0)
        {
            await _playerService.AddItemToBagAsync(state, 2001, totalStones, bound: false);
            response.Gained.Add(new IntPair { Key = 2001, Value = totalStones });
        }
        _playerService.PushToPlayer(state, response);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）扣除指定背包道具数量、标记脏数据并推送背包增量更新包。
     */
    private void ConsumeBagItem(PlayerActorState state, ItemDoc itemDoc, int consumeCount)
    {
        // 1. 根据剩余数量移除整条记录或扣减堆叠数量
        var push = new BagUpdatePush();
        if (itemDoc.Count <= consumeCount)
        {
            state.DbRole.BagItems.Remove(itemDoc);
            push.RemovedUids.Add(itemDoc.Uid);
        }
        else
        {
            itemDoc.Count -= consumeCount;
            push.ChangedItems.Add(_playerService.BuildItemProto(itemDoc));
        }

        // 2. 标记角色存档脏状态并向客户端推送背包变更
        state.Dirty = true;
        _playerService.PushToPlayer(state, push);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）按道具模板 ID 校验总数并跨堆叠格扣除指定数量材料。
     */
    private bool TryConsumeMaterialById(PlayerActorState state, int itemId, int needCount)
    {
        // 1. 统计背包中目标材料的总数量，不足时直接返回失败
        var total = state.DbRole.BagItems.Where(item => item.ItemId == itemId).Sum(item => item.Count);
        if (total < needCount)
        {
            return false;
        }

        // 2. 依次遍历匹配堆叠并扣除直至满足所需数量
        var remaining = needCount;
        foreach (var itemDoc in state.DbRole.BagItems.Where(item => item.ItemId == itemId).ToList())
        {
            if (remaining <= 0)
            {
                break;
            }
            var take = Math.Min(itemDoc.Count, remaining);
            ConsumeBagItem(state, itemDoc, take);
            remaining -= take;
        }
        return true;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）获取指定槽位的装备持久化文档，不存在时自动初始化并挂载至角色列表。
     */
    private static EquipSlotDoc GetOrCreateEquipSlot(Common.Db.DbRole role, int slot)
    {
        // 1. 查找已有槽位文档，存在则直接返回
        var existing = role.EquipSlots.FirstOrDefault(item => item.Slot == slot);
        if (existing is not null)
        {
            return existing;
        }

        // 2. 不存在时创建默认槽位文档并加入角色装备槽位集合
        var created = new EquipSlotDoc { Slot = slot };
        role.EquipSlots.Add(created);
        return created;
    }
}
