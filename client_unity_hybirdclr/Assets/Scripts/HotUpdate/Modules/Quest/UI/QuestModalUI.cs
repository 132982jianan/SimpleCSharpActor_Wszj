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
     功能：独立「任务日志」系统窗口（支持当前进行中任务追踪、NPC 对话推进、领奖以及接取新任务）。
     */
    public sealed class QuestModalUI : BaseUI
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
                _subtitleText.text = $"当前追踪任务数：{role.Quests.Count} | 完成主线与支线任务可获取丰厚金币与经验奖励";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.ClearContainer(_listContent);

            MmoModalHelper.AddTabButton(_tabBar, $"进行中 ({role.Quests.Count})", _activeTab == 0, () => { _activeTab = 0; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "可接取任务", _activeTab == 1, () => { _activeTab = 1; RefreshView(); });

            if (_activeTab == 0)
            {
                RenderActiveQuests(role);
            }
            else
            {
                RenderAvailableQuests(role);
            }
        }

        private void RenderActiveQuests(RoleDetail role)
        {
            if (role.Quests.Count == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, "暂无进行中的任务，可前往「可接取任务」页签接取新任务");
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
                            () => NetClient.Send(new QuestTalkNpcReq { NpcId = npcId, QuestId = capturedQuestId }));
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

        private void RenderAvailableQuests(RoleDetail role)
        {
            if (ConfigManager.Tables == null) return;
            int availableCount = 0;
            foreach (cfg.QuestConfig questCfg in ConfigManager.Tables.TbQuestConfig.DataList)
            {
                bool alreadyOwned = role.Quests.Exists(item => item.QuestId == questCfg.QuestId);
                if (alreadyOwned) continue;
                availableCount++;

                int capturedQuestId = questCfg.QuestId;
                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"[可接取] {questCfg.Name}",
                    $"目标数量 {questCfg.TargetCount} | 奖励：金币 {questCfg.RewardGold} / 经验 {questCfg.RewardExp}",
                    "接取任务",
                    MmoModalHelper.ColBtnSuccess,
                    () => NetClient.Send(new QuestAcceptReq { QuestId = capturedQuestId }));
            }

            if (availableCount == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, "当前所有配置任务均已接取或完成！");
            }
        }
    }
}
