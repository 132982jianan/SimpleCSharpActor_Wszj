using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.MmoSystems;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Modules.World;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.DungeonPvp
{
    /*
     功能：独立「副本与竞技」系统窗口（单人副本 / 无尽爬塔 / 跨服竞技场匹配 / 世界 Boss）。
     */
    public sealed class DungeonPvpModalUI : BaseUI
    {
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

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.DungeonPvpModalUI));
            AddEventListener(EventConst.DungeonStateUpdatedEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "副本 · 爬塔 · 跨服竞技 · 世界 Boss";
            MmoSystemsCtrl.RequestWorldBossList();
            RefreshView();
        }

        private void RefreshView()
        {
            RoleDetail role = PlayerModel.Role;
            if (_subtitleText != null && role != null)
            {
                _subtitleText.text = $"无尽爬塔最高 {role.TowerMaxFloor} 层 | 竞技场积分 {role.ArenaScore} | 匹配状态：{(MmoSystemsCtrl.InMatchQueue ? "匹配中..." : "空闲")}";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.AddTabButton(_tabBar, "副本大厅", _activeTab == 0, () => { _activeTab = 0; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "无尽爬塔", _activeTab == 1, () => { _activeTab = 1; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "跨服竞技", _activeTab == 2, () => { _activeTab = 2; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "世界 Boss", _activeTab == 3, () => { _activeTab = 3; MmoSystemsCtrl.RequestWorldBossList(); RefreshView(); });

            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.AddActionButton(_actionBar, "离开当前副本", MmoModalHelper.ColBtnDanger, () => NetClient.Send(new DungeonLeaveReq()), 140f);

            MmoModalHelper.ClearContainer(_listContent);
            switch (_activeTab)
            {
                case 0: RenderDungeons(); break;
                case 1: RenderTower(role); break;
                case 2: RenderArena(); break;
                case 3: RenderWorldBosses(); break;
            }
        }

        private void RenderDungeons()
        {
            if (ConfigManager.Tables == null) return;
            foreach (cfg.DungeonConfig cfg in ConfigManager.Tables.TbDungeonConfig.DataList)
            {
                if (cfg.DungeonType != 1 && cfg.DungeonType != 2) continue;
                int capturedId = cfg.DungeonId;
                bool isCross = cfg.IsCross;
                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"{cfg.Name}（{(isCross ? "跨服组队" : "单人本")} · {cfg.MinPlayers}~{cfg.MaxPlayers}人）",
                    $"通关奖励：金币 {cfg.RewardGold} / 经验 {cfg.RewardExp} | 限时 {cfg.TimeLimitSec}s",
                    isCross ? "跨服匹配" : "进入副本",
                    isCross ? MmoModalHelper.ColBtnGold : MmoModalHelper.ColBtnPrimary,
                    () =>
                    {
                        if (isCross) NetClient.Send(new MatchStartReq { MatchMode = (int)MatchMode.MatchModeCrossDungeon, DungeonId = capturedId });
                        else { UIManager.HideWindow(UIWindowConst.DungeonPvpModalUI); NetClient.Send(new DungeonEnterReq { DungeonId = capturedId }); }
                    });
            }
        }

        private void RenderTower(RoleDetail role)
        {
            int nextFloor = (role != null ? role.TowerMaxFloor : 0) + 1;
            MmoModalHelper.AddActionRow(
                _listContent,
                $"无尽试炼塔 · 挑战第 {nextFloor} 层",
                "单人极限爬塔挑战，通关即登本服无尽爬塔榜并获得强化材料",
                "开始挑战",
                MmoModalHelper.ColBtnGold,
                () => { UIManager.HideWindow(UIWindowConst.DungeonPvpModalUI); NetClient.Send(new TowerActionReq { ActionType = 1, TargetFloor = nextFloor }); },
                "快速扫荡",
                MmoModalHelper.ColBtnSuccess,
                () => NetClient.Send(new TowerActionReq { ActionType = 2 }));
        }

        private void RenderArena()
        {
            MmoModalHelper.AddActionRow(
                _listContent,
                "荣耀竞技场 1v1（全服跨服实时匹配）",
                "匹配成功后零快照直连跨服竞技场，胜负结算全服竞技场积分与荣誉点",
                MmoSystemsCtrl.InMatchQueue ? "取消匹配" : "开始 1v1",
                MmoSystemsCtrl.InMatchQueue ? MmoModalHelper.ColBtnDanger : MmoModalHelper.ColBtnGold,
                () =>
                {
                    if (MmoSystemsCtrl.InMatchQueue) NetClient.Send(new MatchCancelReq());
                    else NetClient.Send(new MatchStartReq { MatchMode = (int)MatchMode.MatchModeArena1v1 });
                });

            MmoModalHelper.AddActionRow(
                _listContent,
                "荣耀竞技场 3v3（跨服小队乱斗）",
                "6 人跨服实时撮合团战，高额荣誉点奖励",
                MmoSystemsCtrl.InMatchQueue ? "取消匹配" : "开始 3v3",
                MmoSystemsCtrl.InMatchQueue ? MmoModalHelper.ColBtnDanger : MmoModalHelper.ColBtnPrimary,
                () =>
                {
                    if (MmoSystemsCtrl.InMatchQueue) NetClient.Send(new MatchCancelReq());
                    else NetClient.Send(new MatchStartReq { MatchMode = (int)MatchMode.MatchModeArena3v3 });
                });
        }

        private void RenderWorldBosses()
        {
            if (MmoSystemsCtrl.WorldBosses.Count == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, "正在拉取世界 Boss 状态...");
                return;
            }
            for (int index = 0; index < MmoSystemsCtrl.WorldBosses.Count; index++)
            {
                WorldBossEntry boss = MmoSystemsCtrl.WorldBosses[index];
                int targetMapId = boss.MapId;
                string stateText = boss.Alive ? $"存活 ({boss.HpPercent}%)" : "已阵亡等待刷新";
                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"{boss.BossName}（{(boss.IsCross ? "跨服世界Boss" : "本服Boss")} · {stateText}）",
                    $"所在地图 #{boss.MapId} | 上次击杀：{(string.IsNullOrEmpty(boss.LastKillerName) ? "暂无" : boss.LastKillerName)}",
                    "前往挑战",
                    MmoModalHelper.ColBtnGold,
                    () => { UIManager.HideWindow(UIWindowConst.DungeonPvpModalUI); WorldApi.ChangeMap(targetMapId); });
            }
        }
    }
}
