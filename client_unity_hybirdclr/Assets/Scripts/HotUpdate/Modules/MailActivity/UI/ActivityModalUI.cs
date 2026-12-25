using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.MailActivity
{
    /*
     功能：独立「精彩活动」系统窗口（每日签到 / 七日目标 / 每日活跃度宝箱 / 战令奖励，实时同步已领取与未达成状态）。
     */
    public sealed class ActivityModalUI : BaseUI
    {
        private static readonly Color ColBtnDisabled = new Color(0.22f, 0.25f, 0.33f, 0.85f);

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

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.ActivityModalUI));
            AddEventListener(EventConst.PlayerUpdatedEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "精彩活动中心";
            RefreshView();
        }

        private static bool IsActivityClaimed(RoleDetail role, int activityType, int targetId)
        {
            if (role?.ClaimedActivities == null)
            {
                return false;
            }
            string claimKey = $"{activityType}:{targetId}";
            return role.ClaimedActivities.Contains(claimKey);
        }

        private void RefreshView()
        {
            RoleDetail role = PlayerModel.Role;
            if (role == null) return;

            if (_subtitleText != null)
            {
                _subtitleText.text = $"本月已签到 {role.SignInDays} 天 | 今日活跃度 {role.DailyActivity}/100 | 战令等级 Lv.{role.BattlePassLevel}";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.AddTabButton(_tabBar, "每日签到", _activeTab == 0, () => { _activeTab = 0; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "七日目标", _activeTab == 1, () => { _activeTab = 1; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "活跃度宝箱", _activeTab == 2, () => { _activeTab = 2; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "赛季战令", _activeTab == 3, () => { _activeTab = 3; RefreshView(); });

            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.ClearContainer(_listContent);

            if (_activeTab == 0)
            {
                if (role.TodaySigned)
                {
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"今日已完成签到（本月累计 {role.SignInDays} 天）",
                        "明日零点（上海逻辑日）自动刷新签到资格",
                        "已领取",
                        ColBtnDisabled,
                        null);
                }
                else
                {
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"第 {role.SignInDays + 1} 天每日签到福利",
                        "立即签到领取绑定钻石、金币与装备强化石",
                        "立即签到",
                        MmoModalHelper.ColBtnGold,
                        () => NetClient.Send(new ActivityClaimReq { ActivityType = 1, TargetId = role.SignInDays + 1 }));
                }
            }
            else if (_activeTab == 1)
            {
                for (int day = 1; day <= 7; day++)
                {
                    int capturedDay = day;
                    bool claimed = IsActivityClaimed(role, 2, capturedDay);
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"开服七日目标 · 第 {day} 天礼盒",
                        claimed ? "该阶段成长目标礼盒已领取完毕" : "达成成长目标即可领取大量绑钻与养成材料",
                        claimed ? "已领取" : "领取奖励",
                        claimed ? ColBtnDisabled : MmoModalHelper.ColBtnSuccess,
                        claimed ? (System.Action)null : () => NetClient.Send(new ActivityClaimReq { ActivityType = 2, TargetId = capturedDay }));
                }
            }
            else if (_activeTab == 2)
            {
                int[] milestones = { 20, 50, 80, 100 };
                for (int index = 0; index < milestones.Length; index++)
                {
                    int score = milestones[index];
                    bool claimed = IsActivityClaimed(role, 3, score);
                    bool reached = role.DailyActivity >= score;
                    string label = claimed ? "已领取" : (reached ? "开启宝箱" : "未达成");
                    Color btnColor = claimed ? ColBtnDisabled : (reached ? MmoModalHelper.ColBtnGold : ColBtnDisabled);
                    System.Action action = (!claimed && reached)
                        ? () => NetClient.Send(new ActivityClaimReq { ActivityType = 3, TargetId = score })
                        : null;
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"活跃度 {score} 积分宝箱（当前 {role.DailyActivity}/100）",
                        claimed ? "今日该档位活跃宝箱已开启" : "击杀怪物、通关副本可快速累计每日活跃度",
                        label,
                        btnColor,
                        action);
                }
            }
            else
            {
                for (int lv = 1; lv <= 5; lv++)
                {
                    int capturedLv = lv;
                    bool claimed = IsActivityClaimed(role, 4, capturedLv);
                    bool reached = role.BattlePassLevel >= capturedLv;
                    string label = claimed ? "已领取" : (reached ? "领取奖励" : $"需Lv.{lv}");
                    Color btnColor = claimed ? ColBtnDisabled : (reached ? MmoModalHelper.ColBtnPrimary : ColBtnDisabled);
                    System.Action action = (!claimed && reached)
                        ? () => NetClient.Send(new ActivityClaimReq { ActivityType = 4, TargetId = capturedLv })
                        : null;
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"武神赛季战令 · Lv.{lv} 阶段奖励（当前战令 Lv.{role.BattlePassLevel}）",
                        claimed ? "本级赛季战令奖励已领取完毕" : "提升战令等级领取珍稀绑定钻石与神器觉醒碎片",
                        label,
                        btnColor,
                        action);
                }
            }
        }
    }
}
