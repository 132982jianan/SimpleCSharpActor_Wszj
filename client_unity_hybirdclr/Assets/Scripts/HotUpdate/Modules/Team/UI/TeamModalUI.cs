using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.MmoSystems;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Team
{
    /*
     功能：独立「跨服组队」系统窗口（支持大厅查队、自由大世界队/跨服魔龙深渊队创建、加入、查看成员与离队）。
     */
    public sealed class TeamModalUI : BaseUI
    {
        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.TeamModalUI));
            AddEventListener(EventConst.TeamUpdatedEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "跨服组队大厅";
            MmoSystemsCtrl.RequestTeamList();
            RefreshView();
        }

        private void RefreshView()
        {
            TeamInfo myTeam = MmoSystemsCtrl.MyTeam;
            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.ClearContainer(_listContent);

            if (myTeam != null && myTeam.TeamId > 0L)
            {
                if (_subtitleText != null)
                {
                    string targetName = myTeam.TargetDungeonId > 0 ? $"目标副本 #{myTeam.TargetDungeonId}" : "大世界自由探索队";
                    _subtitleText.text = $"我的队伍 #{myTeam.TeamId} | {targetName} | 成员 {myTeam.Members.Count}/{myTeam.MaxMembers}";
                }
                MmoModalHelper.AddActionButton(_actionBar, "刷新队伍", MmoModalHelper.ColBtnPrimary, () => MmoSystemsCtrl.RequestTeamList(), 110f);
                MmoModalHelper.AddActionButton(_actionBar, "离开队伍", MmoModalHelper.ColBtnDanger, () => NetClient.Send(new TeamLeaveReq()), 110f);

                for (int index = 0; index < myTeam.Members.Count; index++)
                {
                    TeamMemberEntry member = myTeam.Members[index];
                    string profName = ConfigManager.GetProfession(member.Profession)?.Name ?? "冒险者";
                    MmoModalHelper.AddInfoRow(
                        _listContent,
                        $"{(member.IsLeader ? "[队长] " : string.Empty)}[{member.SectorId}服] {member.Name} · {profName} Lv.{member.Level}",
                        $"战力 {member.CombatPower} | 状态：{(member.Online ? "在线" : "离线")}");
                }
                return;
            }

            if (_subtitleText != null) _subtitleText.text = "支持 1服/2服 跨服组队，共同挑战魔龙深渊与世界 Boss";
            MmoModalHelper.AddActionButton(_actionBar, "创建自由探索队", MmoModalHelper.ColBtnSuccess, () => NetClient.Send(new TeamCreateReq { TargetDungeonId = 0 }), 148f);
            MmoModalHelper.AddActionButton(_actionBar, "创建魔龙深渊队", MmoModalHelper.ColBtnGold, () => NetClient.Send(new TeamCreateReq { TargetDungeonId = 2 }), 148f);
            MmoModalHelper.AddActionButton(_actionBar, "刷新大厅", MmoModalHelper.ColBtnPrimary, () => MmoSystemsCtrl.RequestTeamList(), 108f);

            if (MmoSystemsCtrl.TeamList.Count == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, "大厅暂无招募中的队伍，点击上方按钮创建一支跨服队伍吧！");
                return;
            }

            for (int index = 0; index < MmoSystemsCtrl.TeamList.Count; index++)
            {
                TeamInfo team = MmoSystemsCtrl.TeamList[index];
                long capturedId = team.TeamId;
                string leaderName = team.Members.Count > 0 ? team.Members[0].Name : "未知";
                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"队伍 #{team.TeamId}（队长：{leaderName} · 人数 {team.Members.Count}/{team.MaxMembers}）",
                    team.TargetDungeonId > 0 ? $"目标：跨服副本 #{team.TargetDungeonId}" : "目标：大世界自由组队",
                    "申请入队",
                    MmoModalHelper.ColBtnSuccess,
                    () => NetClient.Send(new TeamJoinReq { TeamId = capturedId }));
            }
        }
    }
}
