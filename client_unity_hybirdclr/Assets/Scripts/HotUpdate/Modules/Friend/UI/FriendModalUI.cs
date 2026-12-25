using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.MmoSystems;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Friend
{
    /*
     功能：独立「好友」系统窗口（我的好友 / 推荐好友 / 好友申请 / 黑名单，支持一键推荐添加、按角色 ID 申请添加、同意/拒绝、赠礼加好感、删友与拉黑）。
     */
    public sealed class FriendModalUI : BaseUI
    {
        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;
        private InputField _targetRoleIdInput;
        private int _activeTab;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.FriendModalUI));
            AddEventListener(EventConst.FriendUpdatedEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "好友系统";
            MmoSystemsCtrl.RequestFriendList();
            RefreshView();
        }

        private void RefreshView()
        {
            long myRoleId = PlayerModel.Role != null ? PlayerModel.Role.RoleId : 0L;
            List<FriendEntry> friends = MmoSystemsCtrl.Friends;
            List<FriendEntry> recommends = MmoSystemsCtrl.FriendRecommends;
            List<FriendEntry> requests = MmoSystemsCtrl.FriendRequests;
            List<FriendEntry> blacklist = MmoSystemsCtrl.FriendBlacklist;

            if (_subtitleText != null)
            {
                _subtitleText.text = $"我的角色 ID：{myRoleId} | 好友 {friends.Count} · 推荐 {recommends.Count} · 申请 {requests.Count} · 黑名单 {blacklist.Count}";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.ClearContainer(_listContent);

            MmoModalHelper.AddTabButton(_tabBar, $"我的好友 ({friends.Count})", _activeTab == 0, () => { _activeTab = 0; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, $"推荐好友 ({recommends.Count})", _activeTab == 1, () => { _activeTab = 1; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, $"好友申请 ({requests.Count})", _activeTab == 2, () => { _activeTab = 2; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, $"黑名单 ({blacklist.Count})", _activeTab == 3, () => { _activeTab = 3; RefreshView(); });

            _targetRoleIdInput = MmoModalHelper.AddActionInput(_actionBar, "输入目标角色 ID...", 230f);
            MmoModalHelper.AddActionButton(_actionBar, "添加好友", MmoModalHelper.ColBtnSuccess, () => SubmitInputAction(1), 102f);
            MmoModalHelper.AddActionButton(_actionBar, "拉黑", MmoModalHelper.ColBtnDanger, () => SubmitInputAction(5), 82f);
            MmoModalHelper.AddActionButton(
                _actionBar,
                _activeTab == 1 ? "换一批" : "刷新列表",
                MmoModalHelper.ColBtnPrimary,
                () => MmoSystemsCtrl.RequestFriendList(),
                98f);

            if (_activeTab == 0)
            {
                if (friends.Count == 0)
                {
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        "暂无好友，去推荐好友列表一键结识同服与跨服冒险者吧！",
                        $"当前共有 {recommends.Count} 位推荐玩家可直接发送好友申请",
                        "推荐好友",
                        MmoModalHelper.ColBtnGold,
                        () => { _activeTab = 1; RefreshView(); });
                    return;
                }
                for (int index = 0; index < friends.Count; index++)
                {
                    FriendEntry entry = friends[index];
                    long targetId = entry.RoleId;
                    string profName = ConfigManager.GetProfession(entry.Profession)?.Name ?? "冒险者";
                    string onlineText = entry.Online ? "在线" : "离线";
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[{entry.SectorId}服] {entry.Name} · {profName} Lv.{entry.Level} ({onlineText})",
                        $"角色 ID：{entry.RoleId} | 战力 {entry.CombatPower} | 好感度 {entry.Intimacy}",
                        "赠礼+10",
                        MmoModalHelper.ColBtnGold,
                        () => MmoSystemsCtrl.SendFriendAction(7, targetId),
                        "删除好友",
                        MmoModalHelper.ColBtnDanger,
                        () => MmoSystemsCtrl.SendFriendAction(4, targetId));
                }
            }
            else if (_activeTab == 1)
            {
                if (recommends.Count == 0)
                {
                    MmoModalHelper.AddInfoRow(_listContent, "暂时没有更多可推荐的玩家，点击上方「换一批」刷新试试");
                    return;
                }
                for (int index = 0; index < recommends.Count; index++)
                {
                    FriendEntry entry = recommends[index];
                    long targetId = entry.RoleId;
                    string profName = ConfigManager.GetProfession(entry.Profession)?.Name ?? "冒险者";
                    string onlineText = entry.Online ? "在线" : "离线";
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[{entry.SectorId}服] {entry.Name} · {profName} Lv.{entry.Level} ({onlineText})",
                        $"角色 ID：{entry.RoleId} | 战力 {entry.CombatPower}",
                        "加好友",
                        MmoModalHelper.ColBtnSuccess,
                        () => MmoSystemsCtrl.SendFriendAction(1, targetId),
                        "拉黑",
                        MmoModalHelper.ColBtnDanger,
                        () => MmoSystemsCtrl.SendFriendAction(5, targetId));
                }
            }
            else if (_activeTab == 2)
            {
                if (requests.Count == 0)
                {
                    MmoModalHelper.AddInfoRow(_listContent, "当前没有待处理的好友申请");
                    return;
                }
                for (int index = 0; index < requests.Count; index++)
                {
                    FriendEntry entry = requests[index];
                    long targetId = entry.RoleId;
                    string profName = ConfigManager.GetProfession(entry.Profession)?.Name ?? "冒险者";
                    string onlineText = entry.Online ? "在线" : "离线";
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[{entry.SectorId}服] {entry.Name} · {profName} Lv.{entry.Level} ({onlineText})",
                        $"角色 ID：{entry.RoleId} | 战力 {entry.CombatPower} | 请求添加您为好友",
                        "同意",
                        MmoModalHelper.ColBtnSuccess,
                        () => MmoSystemsCtrl.SendFriendAction(2, targetId),
                        "拒绝",
                        MmoModalHelper.ColBtnDanger,
                        () => MmoSystemsCtrl.SendFriendAction(3, targetId));
                }
            }
            else
            {
                if (blacklist.Count == 0)
                {
                    MmoModalHelper.AddInfoRow(_listContent, "黑名单为空");
                    return;
                }
                for (int index = 0; index < blacklist.Count; index++)
                {
                    FriendEntry entry = blacklist[index];
                    long targetId = entry.RoleId;
                    string profName = ConfigManager.GetProfession(entry.Profession)?.Name ?? "冒险者";
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[{entry.SectorId}服] {entry.Name} · {profName} Lv.{entry.Level}",
                        $"角色 ID：{entry.RoleId} | 战力 {entry.CombatPower}",
                        "移出黑名单",
                        MmoModalHelper.ColBtnPrimary,
                        () => MmoSystemsCtrl.SendFriendAction(6, targetId));
                }
            }
        }

        private void SubmitInputAction(int actionType)
        {
            string rawText = _targetRoleIdInput != null ? FormatUtil.Trim(_targetRoleIdInput.text) : string.Empty;
            if (!long.TryParse(rawText, out long targetRoleId) || targetRoleId <= 0L)
            {
                ToastManager.Show("请输入有效的目标角色 ID", ToastKindConst.Error);
                return;
            }
            MmoSystemsCtrl.SendFriendAction(actionType, targetRoleId);
        }
    }
}
