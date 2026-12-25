using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Modules.World;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Quest
{
    /*
     功能：独立「任务日志」系统窗口（展示主线/支线/日常进度、NPC 对话推进与领奖）。
     */
    public sealed class QuestModalUI : BaseUI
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

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.QuestModalUI));
            AddEventListener(EventConst.QuestUpdatedEvent, RefreshView);
            AddEventListener(EventConst.PlayerUpdatedEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "任务日志";
            RefreshView();
        }

        private void RefreshView()
        {
            RoleDetail role = PlayerModel.Role;
            if (role == null) return;

            if (_subtitleText != null)
            {
                _subtitleText.text = $"当前追踪任务数：{role.Quests.Count} | 完成主线可解锁更多区域与丰厚奖励";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.ClearContainer(_listContent);

            if (role.Quests.Count == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, "暂无进行中的任务");
                return;
            }

            for (int index = 0; index < role.Quests.Count; index++)
            {
                QuestEntry quest = role.Quests[index];
                cfg.QuestConfig cfg = ConfigManager.Tables?.TbQuestConfig?.GetOrDefault(quest.QuestId);
                string title = cfg != null ? cfg.Name : $"任务#{quest.QuestId}";
                int targetCount = cfg != null ? cfg.TargetCount : 1;
                string rewardDesc = cfg != null ? $"奖励：金币 {cfg.RewardGold} / 经验 {cfg.RewardExp}" : string.Empty;
                int capturedQuestId = quest.QuestId;

                if (quest.State == 2)
                {
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"{title}（已完成 {quest.Progress}/{targetCount}）",
                        rewardDesc,
                        "领取奖励",
                        MmoModalHelper.ColBtnSuccess,
                        () => NetClient.Send(new QuestClaimReq { QuestId = capturedQuestId }));
                }
                else if (quest.State == 1)
                {
                    if (cfg != null && cfg.TargetType == 1)
                    {
                        int npcId = cfg.TargetId > 0 ? cfg.TargetId : 101;
                        MmoModalHelper.AddActionRow(
                            _listContent,
                            $"{title}（进行中 {quest.Progress}/{targetCount}）",
                            $"前往主城与 NPC #{npcId} 对话 | {rewardDesc}",
                            "对话 NPC",
                            MmoModalHelper.ColBtnPrimary,
                            () => NetClient.Send(new QuestTalkNpcReq { NpcId = npcId }));
                    }
                    else
                    {
                        MmoModalHelper.AddActionRow(
                            _listContent,
                            $"{title}（进行中 {quest.Progress}/{targetCount}）",
                            rewardDesc,
                            "前往原野",
                            MmoModalHelper.ColBtnGold,
                            () => { UIManager.HideWindow(UIWindowConst.QuestModalUI); WorldApi.ChangeMap(102); });
                    }
                }
                else
                {
                    MmoModalHelper.AddInfoRow(_listContent, $"{title}（已领奖）", rewardDesc);
                }
            }
        }
    }
}
