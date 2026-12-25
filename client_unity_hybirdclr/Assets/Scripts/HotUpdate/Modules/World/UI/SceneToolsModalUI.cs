using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.World
{
    /*
     功能：独立「玩家信息与场景工具」窗口（玩家资料与一键复制 ID / 地图分线切换 / PK 模式与打断施法 / 观摩场景玩家详情）。
     */
    public sealed class SceneToolsModalUI : BaseUI
    {
        private static readonly string[] SlotNames = { "", "武器", "护甲", "头盔", "战靴", "指环" };

        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;
        private InputField _inspectRoleIdInput;
        private int _activeTab;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.SceneToolsModalUI));
            AddEventListener(EventConst.WorldLinesUpdatedEvent, RefreshView);
            AddEventListener(EventConst.InspectPlayerUpdatedEvent, RefreshView);
            AddEventListener(EventConst.PlayerUpdatedEvent, RefreshView);
            AddEventListener(EventConst.WorldEnteredEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (args is int initialTab && initialTab >= 0 && initialTab <= 3)
            {
                _activeTab = initialTab;
            }
            if (_titleText != null) _titleText.text = "角色信息与场景工具";
            if (_activeTab == 1)
            {
                WorldApi.GetLineList();
            }
            RefreshView();
        }

        private void RefreshView()
        {
            RoleDetail role = PlayerModel.Role;
            long myRoleId = PlayerModel.RoleId;
            string pkName = GetPkModeName(WorldModel.PkMode);

            if (_subtitleText != null)
            {
                _subtitleText.text = $"角色 ID：{myRoleId} | 当前地图 #{WorldModel.MapId} · {WorldModel.LineId}线 | PK 模式：{pkName}";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.ClearContainer(_listContent);

            MmoModalHelper.AddTabButton(_tabBar, "玩家信息", _activeTab == 0, () => { _activeTab = 0; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "地图分线", _activeTab == 1, () => { _activeTab = 1; WorldApi.GetLineList(); RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "PK 与战斗", _activeTab == 2, () => { _activeTab = 2; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "观摩玩家", _activeTab == 3, () => { _activeTab = 3; RefreshView(); });

            switch (_activeTab)
            {
                case 0: RenderSelfProfile(role); break;
                case 1: RenderMapLines(); break;
                case 2: RenderPkAndCombat(); break;
                case 3: RenderInspectPlayer(); break;
            }
        }

        private void RenderSelfProfile(RoleDetail role)
        {
            if (role == null)
            {
                MmoModalHelper.AddInfoRow(_listContent, "角色档案尚未加载");
                return;
            }

            long myRoleId = role.RoleId;
            MmoModalHelper.AddActionButton(_actionBar, "复制角色 ID", MmoModalHelper.ColBtnGold, () => CopyRoleId(myRoleId), 132f);
            MmoModalHelper.AddActionButton(_actionBar, "查验自身档案", MmoModalHelper.ColBtnPrimary, () => WorldApi.InspectPlayer(myRoleId), 132f);

            string profName = ConfigManager.GetProfession(role.Profession)?.Name ?? "冒险者";
            string guildText = string.IsNullOrEmpty(role.GuildName) ? "未加入公会" : role.GuildName;

            MmoModalHelper.AddActionRow(
                _listContent,
                $"{role.Name} · {profName} Lv.{role.Level}（[{role.SectorId}服]）",
                $"角色 ID：{role.RoleId} | 综合战力 {role.CombatPower} | 公会：{guildText}",
                "复制 ID",
                MmoModalHelper.ColBtnGold,
                () => CopyRoleId(myRoleId));

            MmoModalHelper.AddInfoRow(
                _listContent,
                $"生命 {role.Hp}/{role.MaxHp} | 法力 {role.Mp}/{role.MaxMp} | 经验 {role.Exp}",
                $"PK 模式：{GetPkModeName(WorldModel.PkMode)} | 红名值 {role.EvilValue} | 竞技场积分 {role.ArenaScore} | 爬塔最高 {role.TowerMaxFloor} 层");

            MmoModalHelper.AddInfoRow(
                _listContent,
                $"金币 {FormatUtil.FormatNumber(PlayerModel.GetCurrency(CurrencyType.CurrencyGold))} | 钻石 {FormatUtil.FormatNumber(PlayerModel.GetCurrency(CurrencyType.CurrencyDiamond))} | 绑钻 {FormatUtil.FormatNumber(PlayerModel.GetCurrency(CurrencyType.CurrencyBindDiamond))}",
                $"坐骑 {role.MountLevel} 阶 | 翅膀 {role.WingLevel} 阶 | 神器 Lv.{role.ArtifactLevel} | 剩余天赋点 {role.TalentPoints}");

            for (int slotIndex = 1; slotIndex <= 5; slotIndex++)
            {
                EquipSlotData slot = role.EquipSlots.Find(item => item.Slot == slotIndex);
                string equipName = "未穿戴";
                int enhanceLv = slot != null ? slot.EnhanceLevel : 0;
                int refineLv = slot != null && slot.Equip != null ? slot.Equip.RefineLevel : 0;
                if (slot != null && slot.Equip != null && slot.Equip.ItemId > 0)
                {
                    cfg.ItemConfig cfg = ConfigManager.GetItem(slot.Equip.ItemId);
                    equipName = cfg != null ? cfg.Name : $"装备#{slot.Equip.ItemId}";
                }
                MmoModalHelper.AddInfoRow(
                    _listContent,
                    $"[{SlotNames[slotIndex]}] {equipName}",
                    $"强化 +{enhanceLv} | 精炼 +{refineLv}");
            }
        }

        private void RenderMapLines()
        {
            MmoModalHelper.AddActionButton(_actionBar, "刷新分线列表", MmoModalHelper.ColBtnPrimary, () => WorldApi.GetLineList(), 132f);

            List<MapLineInfo> lines = WorldModel.AvailableLines;
            if (lines == null || lines.Count == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, "正在拉取当前地图可用分线，或当前地图仅开放单线...");
                return;
            }

            for (int index = 0; index < lines.Count; index++)
            {
                MapLineInfo line = lines[index];
                bool isCurrent = line.LineId == WorldModel.LineId;
                int targetLineId = line.LineId;
                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"第 {line.LineId} 分线 {(isCurrent ? "【当前所在】" : string.Empty)}",
                    $"在线人数 {line.PlayerCount}/{line.MaxPlayers} | 归属节点 #{line.NodeId}",
                    isCurrent ? "当前分线" : "切换分线",
                    isCurrent ? MmoModalHelper.ColTabNormal : MmoModalHelper.ColBtnSuccess,
                    isCurrent ? null : (System.Action)(() => WorldApi.SwitchLine(targetLineId)));
            }
        }

        private void RenderPkAndCombat()
        {
            MmoModalHelper.AddActionButton(_actionBar, "中断当前施法", MmoModalHelper.ColBtnDanger, () => WorldApi.InterruptSkill(), 136f);

            MmoModalHelper.AddActionRow(
                _listContent,
                $"和平模式 {(WorldModel.PkMode == 0 ? "【当前生效】" : string.Empty)}",
                "仅可攻击怪物与敌对 NPC，不会误伤任何其他玩家",
                WorldModel.PkMode == 0 ? "已启用" : "切换和平",
                WorldModel.PkMode == 0 ? MmoModalHelper.ColTabNormal : MmoModalHelper.ColBtnSuccess,
                WorldModel.PkMode == 0 ? null : (System.Action)(() => WorldApi.SetPkMode(0)));

            MmoModalHelper.AddActionRow(
                _listContent,
                $"队盟模式 {(WorldModel.PkMode == 1 ? "【当前生效】" : string.Empty)}",
                "保护同队与同公会成员，可攻击非友方野外玩家",
                WorldModel.PkMode == 1 ? "已启用" : "切换队盟",
                WorldModel.PkMode == 1 ? MmoModalHelper.ColTabNormal : MmoModalHelper.ColBtnPrimary,
                WorldModel.PkMode == 1 ? null : (System.Action)(() => WorldApi.SetPkMode(1)));

            MmoModalHelper.AddActionRow(
                _listContent,
                $"全体模式 {(WorldModel.PkMode == 2 ? "【当前生效】" : string.Empty)}",
                "野外非安全区可自由攻击所有其他玩家，请谨慎开启",
                WorldModel.PkMode == 2 ? "已启用" : "切换全体",
                WorldModel.PkMode == 2 ? MmoModalHelper.ColTabNormal : MmoModalHelper.ColBtnDanger,
                WorldModel.PkMode == 2 ? null : (System.Action)(() => WorldApi.SetPkMode(2)));

            if (WorldModel.LatestDungeonState != null)
            {
                MapDungeonStatePush state = WorldModel.LatestDungeonState;
                MmoModalHelper.AddInfoRow(
                    _listContent,
                    $"最近副本状态：副本 #{state.DungeonId} · 波次 {state.CurrentWave}/{state.TotalWaves}",
                    $"击杀 {state.KilledMonsters}/{state.TargetMonsters} | 剩余 {state.RemainingSec}s | 评星 {state.StarRating}★");
            }
        }

        private void RenderInspectPlayer()
        {
            _inspectRoleIdInput = MmoModalHelper.AddActionInput(_actionBar, "输入要观摩的角色 ID...", 240f);
            MmoModalHelper.AddActionButton(_actionBar, "查看玩家详情", MmoModalHelper.ColBtnPrimary, OnClickInspectInput, 132f);
            MmoModalHelper.AddActionButton(_actionBar, "观摩自己", MmoModalHelper.ColBtnGold, () => WorldApi.InspectPlayer(PlayerModel.RoleId), 104f);

            MapInspectPlayerResp inspect = WorldModel.LastInspectResult;
            if (inspect != null && inspect.Brief != null)
            {
                long targetId = inspect.Brief.RoleId;
                string profName = ConfigManager.GetProfession(inspect.Brief.Profession)?.Name ?? "冒险者";
                string guildName = string.IsNullOrEmpty(inspect.GuildName) ? "无公会" : inspect.GuildName;
                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"[观摩结果] {inspect.Brief.Name} · {profName} Lv.{inspect.Brief.Level}",
                    $"角色 ID：{targetId} | 战力 {inspect.Brief.CombatPower} | 公会：{guildName}",
                    "复制 ID",
                    MmoModalHelper.ColBtnGold,
                    () => CopyRoleId(targetId));

                if (inspect.Equips != null)
                {
                    for (int index = 0; index < inspect.Equips.Count; index++)
                    {
                        EquipSlotData slot = inspect.Equips[index];
                        string slotTitle = slot.Slot >= 1 && slot.Slot < SlotNames.Length ? SlotNames[slot.Slot] : $"槽位{slot.Slot}";
                        string equipName = "空";
                        if (slot.Equip != null && slot.Equip.ItemId > 0)
                        {
                            cfg.ItemConfig itemCfg = ConfigManager.GetItem(slot.Equip.ItemId);
                            equipName = itemCfg != null ? itemCfg.Name : $"装备#{slot.Equip.ItemId}";
                        }
                        MmoModalHelper.AddInfoRow(_listContent, $"  [{slotTitle}] {equipName}", $"强化 +{slot.EnhanceLevel} | 精炼 +{(slot.Equip != null ? slot.Equip.RefineLevel : 0)}");
                    }
                }
            }

            int nearbyCount = 0;
            foreach (KeyValuePair<long, MapEntityBrief> pair in WorldModel.Entities)
            {
                MapEntityBrief entity = pair.Value;
                if (entity.EntityType != (int)MapEntityType.EntityPlayer) continue;
                nearbyCount++;
                long targetId = entity.EntityId;
                string profName = ConfigManager.GetProfession(entity.ConfigId)?.Name ?? "冒险者";
                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"[附近玩家] [{entity.SectorId}服] {entity.Name} · {profName} Lv.{entity.Level}",
                    $"角色 ID：{targetId} | HP {entity.Hp}/{entity.MaxHp}",
                    "观摩详情",
                    MmoModalHelper.ColBtnPrimary,
                    () => WorldApi.InspectPlayer(targetId),
                    "复制 ID",
                    MmoModalHelper.ColBtnGold,
                    () => CopyRoleId(targetId));
            }

            if (nearbyCount == 0 && inspect == null)
            {
                MmoModalHelper.AddInfoRow(_listContent, "当前视野内没有其他玩家，可在上方输入目标角色 ID 或点击「观摩自己」查看");
            }
        }

        private void OnClickInspectInput()
        {
            string rawText = _inspectRoleIdInput != null ? FormatUtil.Trim(_inspectRoleIdInput.text) : string.Empty;
            if (!long.TryParse(rawText, out long targetRoleId) || targetRoleId <= 0L)
            {
                ToastManager.Show("请输入有效的目标角色 ID", ToastKindConst.Error);
                return;
            }
            WorldApi.InspectPlayer(targetRoleId);
        }

        private static void CopyRoleId(long roleId)
        {
            GUIUtility.systemCopyBuffer = roleId.ToString();
            ToastManager.Show($"已复制角色 ID：{roleId}", ToastKindConst.Ok);
        }

        private static string GetPkModeName(int pkMode)
        {
            return pkMode == 0 ? "和平" : (pkMode == 1 ? "队盟" : "全体");
        }
    }
}
