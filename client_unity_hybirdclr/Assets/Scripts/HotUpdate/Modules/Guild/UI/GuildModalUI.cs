using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.MmoSystems;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Guild
{
    /*
     功能：独立「公会」系统窗口（公会列表/创建/加入/成员管理/审批/改公告/捐献/科技升级/退出解散）。
     */
    public sealed class GuildModalUI : BaseUI
    {
        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;
        private int _activeTab;
        private InputField _guildNameInput;
        private InputField _guildNoticeInput;
        private InputField _manageNoticeInput;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.GuildModalUI));
            AddEventListener(EventConst.GuildUpdatedEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "公会系统";
            MmoSystemsCtrl.RequestGuildList();
            RefreshView();
        }

        private void RefreshView()
        {
            GuildDetail myGuild = MmoSystemsCtrl.MyGuild;
            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.ClearContainer(_listContent);

            if (myGuild == null || myGuild.Summary == null || myGuild.Summary.GuildId <= 0L)
            {
                if (_subtitleText != null) _subtitleText.text = "您尚未加入公会，可输入名称创建新公会或申请加入本区公会";

                MmoModalHelper.AddTabButton(_tabBar, "本区公会列表", true, () => MmoSystemsCtrl.RequestGuildList());

                _guildNameInput = MmoModalHelper.AddActionInput(_actionBar, "输入新公会名...", 210f);
                _guildNoticeInput = MmoModalHelper.AddActionInput(_actionBar, "公会公告（可选）", 230f, "欢迎各位冒险者！");
                MmoModalHelper.AddActionButton(_actionBar, "创建公会", MmoModalHelper.ColBtnGold, OnClickCreateGuild, 118f);
                MmoModalHelper.AddActionButton(_actionBar, "刷新列表", MmoModalHelper.ColBtnPrimary, () => MmoSystemsCtrl.RequestGuildList(), 100f);

                if (MmoSystemsCtrl.GuildList.Count == 0)
                {
                    MmoModalHelper.AddInfoRow(_listContent, "当前区服暂无公会，快来创建全服第一个公会吧！");
                    return;
                }

                for (int index = 0; index < MmoSystemsCtrl.GuildList.Count; index++)
                {
                    GuildSummary item = MmoSystemsCtrl.GuildList[index];
                    long capturedId = item.GuildId;
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"{item.Name} Lv.{item.Level}（成员 {item.MemberCount}/{item.MaxMembers} · 会长：{item.LeaderName}）",
                        $"公告：{item.Notice} | 总战力 {item.TotalPower}",
                        "加入公会",
                        MmoModalHelper.ColBtnSuccess,
                        () => NetClient.Send(new GuildJoinReq { GuildId = capturedId }));
                }
                return;
            }

            long myRoleId = PlayerModel.RoleId;
            int myPosition = 1;
            for (int index = 0; index < myGuild.Members.Count; index++)
            {
                if (myGuild.Members[index].RoleId == myRoleId)
                {
                    myPosition = myGuild.Members[index].Position;
                    break;
                }
            }
            bool canManage = myPosition >= 3;
            if (!canManage && _activeTab == 2)
            {
                _activeTab = 0;
            }

            if (_subtitleText != null)
            {
                _subtitleText.text = $"【{myGuild.Summary.Name}】Lv.{myGuild.Summary.Level} | 成员 {myGuild.Summary.MemberCount}/{myGuild.Summary.MaxMembers} | 资金 {myGuild.Fund} | 公告：{myGuild.Summary.Notice}";
            }

            MmoModalHelper.AddTabButton(_tabBar, "公会成员", _activeTab == 0, () => { _activeTab = 0; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "公会科技", _activeTab == 1, () => { _activeTab = 1; RefreshView(); });
            if (canManage)
            {
                MmoModalHelper.AddTabButton(_tabBar, $"公会管理 ({myGuild.Applicants.Count})", _activeTab == 2, () => { _activeTab = 2; RefreshView(); });
            }

            if (_activeTab == 2 && canManage)
            {
                _manageNoticeInput = MmoModalHelper.AddActionInput(_actionBar, "输入新公会公告...", 290f, myGuild.Summary.Notice);
                MmoModalHelper.AddActionButton(_actionBar, "修改公告", MmoModalHelper.ColBtnGold, OnClickUpdateNotice, 108f);
                if (myPosition == 4)
                {
                    MmoModalHelper.AddActionButton(_actionBar, "解散公会", MmoModalHelper.ColBtnDanger, () => NetClient.Send(new GuildLeaveReq { Dissolve = true }), 108f);
                }

                if (myGuild.Applicants.Count == 0)
                {
                    MmoModalHelper.AddInfoRow(_listContent, "当前没有待审批的入会申请（可在上方修改公告或成员页任免/踢人）");
                    return;
                }
                for (int index = 0; index < myGuild.Applicants.Count; index++)
                {
                    GuildMemberEntry applicant = myGuild.Applicants[index];
                    long targetId = applicant.RoleId;
                    string profName = ConfigManager.GetProfession(applicant.Profession)?.Name ?? "冒险者";
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[申请] {applicant.Name} · {profName} Lv.{applicant.Level}",
                        $"角色 ID：{applicant.RoleId} | 战力 {applicant.CombatPower}",
                        "同意入会",
                        MmoModalHelper.ColBtnSuccess,
                        () => NetClient.Send(new GuildManageReq { ActionType = 1, TargetRoleId = targetId }),
                        "拒绝",
                        MmoModalHelper.ColBtnDanger,
                        () => NetClient.Send(new GuildManageReq { ActionType = 2, TargetRoleId = targetId }));
                }
                return;
            }

            MmoModalHelper.AddActionButton(_actionBar, "金币捐献", MmoModalHelper.ColBtnPrimary, () => NetClient.Send(new GuildDonateReq { DonateType = 1 }), 116f);
            MmoModalHelper.AddActionButton(_actionBar, "钻石捐献", MmoModalHelper.ColBtnGold, () => NetClient.Send(new GuildDonateReq { DonateType = 2 }), 116f);
            MmoModalHelper.AddActionButton(_actionBar, "刷新", MmoModalHelper.ColBtnSuccess, () => MmoSystemsCtrl.RequestGuildList(), 84f);
            MmoModalHelper.AddActionButton(_actionBar, "退出公会", MmoModalHelper.ColBtnDanger, () => NetClient.Send(new GuildLeaveReq { Dissolve = false }), 110f);

            if (_activeTab == 0)
            {
                for (int index = 0; index < myGuild.Members.Count; index++)
                {
                    GuildMemberEntry member = myGuild.Members[index];
                    string posName = member.Position == 4 ? "会长" : (member.Position == 3 ? "副会长" : (member.Position == 2 ? "长老" : "成员"));
                    string profName = ConfigManager.GetProfession(member.Profession)?.Name ?? "冒险者";
                    string title = $"[{posName}] {member.Name} · {profName} Lv.{member.Level} ({(member.Online ? "在线" : "离线")})";
                    string sub = $"战力 {member.CombatPower} | 累计贡献 {member.TotalDonate}";

                    if (canManage && member.RoleId != myRoleId && member.Position < myPosition)
                    {
                        long targetId = member.RoleId;
                        bool canTransferLeader = myPosition == 4 && member.Position == 3;
                        int nextPos = member.Position < 3 ? member.Position + 1 : 1;
                        string promoteLabel = canTransferLeader ? "转让会长" : (nextPos > member.Position ? "升职" : "降为成员");
                        MmoModalHelper.AddActionRow(
                            _listContent,
                            title,
                            sub,
                            promoteLabel,
                            MmoModalHelper.ColBtnGold,
                            () =>
                            {
                                if (canTransferLeader)
                                {
                                    NetClient.Send(new GuildManageReq { ActionType = 6, TargetRoleId = targetId });
                                }
                                else
                                {
                                    NetClient.Send(new GuildManageReq { ActionType = 4, TargetRoleId = targetId, NewPosition = nextPos });
                                }
                            },
                            "踢出",
                            MmoModalHelper.ColBtnDanger,
                            () => NetClient.Send(new GuildManageReq { ActionType = 3, TargetRoleId = targetId }));
                    }
                    else
                    {
                        MmoModalHelper.AddInfoRow(_listContent, title, sub);
                    }
                }
            }
            else if (ConfigManager.Tables != null)
            {
                foreach (cfg.GrowthConfig tech in ConfigManager.Tables.TbGrowthConfig.DataList)
                {
                    if (tech.Kind != "GUILD_TECH") continue;
                    IntPair current = myGuild.Techs.Find(t => t.Key == tech.Id);
                    long level = current != null ? current.Value : 0L;
                    int capturedTechId = tech.Id;
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"{tech.Name} Lv.{level}/{tech.MaxLevel}",
                        $"生命+{tech.HpBonus} 攻击+{tech.AtkBonus} 防御+{tech.ArmorBonus} | 升级消耗资金 {tech.CostBase}",
                        "升级科技",
                        MmoModalHelper.ColBtnGold,
                        () => NetClient.Send(new GuildTechUpgradeReq { TechId = capturedTechId }));
                }
            }
        }

        private void OnClickCreateGuild()
        {
            string name = _guildNameInput != null ? FormatUtil.Trim(_guildNameInput.text) : string.Empty;
            string notice = _guildNoticeInput != null ? FormatUtil.Trim(_guildNoticeInput.text) : "欢迎加入！";
            if (string.IsNullOrEmpty(name))
            {
                ToastManager.Show("请输入公会名称", ToastKindConst.Error);
                return;
            }
            NetClient.Send(new GuildCreateReq { Name = name, Notice = notice });
        }

        private void OnClickUpdateNotice()
        {
            string notice = _manageNoticeInput != null ? FormatUtil.Trim(_manageNoticeInput.text) : string.Empty;
            NetClient.Send(new GuildManageReq { ActionType = 5, Notice = notice });
        }
    }
}
