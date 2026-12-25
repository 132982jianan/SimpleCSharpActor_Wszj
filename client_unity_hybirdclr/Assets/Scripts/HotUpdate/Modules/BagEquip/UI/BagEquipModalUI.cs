using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.MmoSystems;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.BagEquip
{
    /*
     功能：独立「背包与装备打造」系统窗口（支持装备部位强化/精炼、背包道具穿戴/使用/分解/上架与整理）。
     */
    public sealed class BagEquipModalUI : BaseUI
    {
        private static readonly string[] SlotNames = { "", "武器", "护甲", "头盔", "战靴", "指环" };

        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;
        private int _activeTab;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.BagEquipModalUI));
            AddEventListener(EventConst.BagUpdatedEvent, RefreshView);
            AddEventListener(EventConst.PlayerUpdatedEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "背包与装备打造";
            RefreshView();
        }

        private void RefreshView()
        {
            RoleDetail role = PlayerModel.Role;
            if (role == null) return;

            if (_subtitleText != null)
            {
                _subtitleText.text = $"综合战力 {role.CombatPower} | 背包物品 {role.BagItems.Count}/100 | 金币 {FormatUtil.FormatNumber(PlayerModel.GetCurrency(CurrencyType.CurrencyGold))}";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.AddTabButton(_tabBar, "身上装备", _activeTab == 0, () => { _activeTab = 0; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "背包物品", _activeTab == 1, () => { _activeTab = 1; RefreshView(); });

            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.AddActionButton(_actionBar, "整理背包", MmoModalHelper.ColBtnPrimary, () => MmoSystemsCtrl.RequestBagSort(), 124f);

            MmoModalHelper.ClearContainer(_listContent);
            if (_activeTab == 0)
            {
                RenderEquipSlots(role);
            }
            else
            {
                RenderBagItems(role);
            }
        }

        private void RenderEquipSlots(RoleDetail role)
        {
            for (int slotIndex = 1; slotIndex <= 5; slotIndex++)
            {
                EquipSlotData slot = role.EquipSlots.Find(item => item.Slot == slotIndex);
                int enhanceLv = slot != null ? slot.EnhanceLevel : 0;
                int refineLv = slot != null && slot.Equip != null ? slot.Equip.RefineLevel : 0;
                string equipName = "未穿戴装备";
                if (slot != null && slot.Equip != null && slot.Equip.ItemId > 0)
                {
                    cfg.ItemConfig cfg = ConfigManager.GetItem(slot.Equip.ItemId);
                    equipName = cfg != null ? cfg.Name : $"装备#{slot.Equip.ItemId}";
                }

                int capturedSlot = slotIndex;
                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"[{SlotNames[slotIndex]}] {equipName}",
                    $"部位强化 +{enhanceLv} | 精炼 +{refineLv} | 镶嵌宝石 {slot?.GemIds?.Count ?? 0} 颗",
                    "部位强化",
                    MmoModalHelper.ColBtnGold,
                    () => NetClient.Send(new EquipEnhanceReq { Slot = capturedSlot }),
                    "精炼升阶",
                    MmoModalHelper.ColBtnPrimary,
                    () => NetClient.Send(new EquipRefineReq { Slot = capturedSlot }));
            }
        }

        private void RenderBagItems(RoleDetail role)
        {
            if (role.BagItems.Count == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, "背包空空如也，去翡翠原野击杀怪物或打开商城获取装备与材料吧！");
                return;
            }

            for (int index = 0; index < role.BagItems.Count; index++)
            {
                ItemData item = role.BagItems[index];
                cfg.ItemConfig itemCfg = ConfigManager.GetItem(item.ItemId);
                string itemName = itemCfg != null ? itemCfg.Name : $"道具#{item.ItemId}";
                string bindText = item.Bound ? "绑定" : "可交易";
                int category = itemCfg != null ? itemCfg.Category : 0;
                long capturedUid = item.Uid;

                if (category == 1)
                {
                    cfg.EquipConfig equipCfg = ConfigManager.Tables?.TbEquipConfig?.GetOrDefault(item.ItemId);
                    int targetSlot = equipCfg != null ? equipCfg.Slot : 1;
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"{itemName} x{item.Count}（{bindText}）",
                        $"装备评分 {item.Score} | 部位 {SlotNames[Mathf.Clamp(targetSlot, 1, 5)]}",
                        "穿戴",
                        MmoModalHelper.ColBtnSuccess,
                        () => NetClient.Send(new EquipWearReq { ItemUid = capturedUid, Slot = targetSlot }),
                        "分解",
                        MmoModalHelper.ColBtnDanger,
                        () =>
                        {
                            EquipDecomposeReq req = new EquipDecomposeReq();
                            req.ItemUids.Add(capturedUid);
                            NetClient.Send(req);
                        });
                }
                else if (category == 4)
                {
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"{itemName} x{item.Count}（{bindText}）",
                        "消耗品 / 恢复药水 / 经验丹",
                        "使用",
                        MmoModalHelper.ColBtnPrimary,
                        () => NetClient.Send(new BagUseItemReq { ItemUid = capturedUid, Count = 1 }));
                }
                else
                {
                    MmoModalHelper.AddInfoRow(_listContent, $"{itemName} x{item.Count}（{bindText}）", "养成打造材料 / 宝石（可在装备、养成或拍卖行中使用）");
                }
            }
        }
    }
}
