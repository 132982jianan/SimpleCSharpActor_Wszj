using System.Text;
using SimpleRustActor.HotUpdate.AutoFight;
using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.Chat;
using SimpleRustActor.HotUpdate.Modules.Clock;
using SimpleRustActor.HotUpdate.Modules.Login;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Modules.Rank;
using SimpleRustActor.HotUpdate.Modules.Shop;
using SimpleRustActor.HotUpdate.Proto;
using SimpleRustActor.HotUpdate.Scene3D;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.World
{
    /*
     功能：3D Action MMORPG 主世界 HUD 视图（12 大独立系统按钮直达各自专属窗口，零耦合零拼盘）。
     */
    public sealed class WorldHudUI : BaseUI
    {
        private Text _roleInfoText;
        private Text _currencyText;
        private Text _mapInfoText;
        private Text _clockText;
        private Text _chatLogText;
        private Button _chatChannelButton;
        private InputField _chatInput;
        private Button _autoFightButton;
        private Button _dodgeButton;
        private Image _dodgeCdFill;
        private Text _dodgeCdText;
        private Button[] _skillButtons;
        private Image[] _skillCdFills;
        private Text[] _skillCdTexts;

        public override void OnInit()
        {
            _roleInfoText = GetText(UIRefKeyConst.HudRoleInfoText);
            _currencyText = GetText(UIRefKeyConst.HudCurrencyText);
            _mapInfoText = GetText(UIRefKeyConst.HudMapInfoText);
            _clockText = GetText(UIRefKeyConst.HudClockText);
            _chatLogText = GetText(UIRefKeyConst.HudChatLogText);
            _chatChannelButton = GetButton(UIRefKeyConst.HudChatChannelButton);
            _chatInput = GetInput(UIRefKeyConst.HudChatInput);
            _autoFightButton = GetButton(UIRefKeyConst.HudAutoFightButton);
            _dodgeButton = GetButton(UIRefKeyConst.HudDodgeButton);
            _dodgeCdFill = GetImage(UIRefKeyConst.HudDodgeCdFill);
            _dodgeCdText = GetText(UIRefKeyConst.HudDodgeCdText);

            _skillButtons = new[]
            {
                GetButton(UIRefKeyConst.HudSkill1Button),
                GetButton(UIRefKeyConst.HudSkill2Button),
                GetButton(UIRefKeyConst.HudSkill3Button),
                GetButton(UIRefKeyConst.HudSkill4Button),
            };
            _skillCdFills = new[]
            {
                GetImage(UIRefKeyConst.HudSkill1CdFill),
                GetImage(UIRefKeyConst.HudSkill2CdFill),
                GetImage(UIRefKeyConst.HudSkill3CdFill),
                GetImage(UIRefKeyConst.HudSkill4CdFill),
            };
            _skillCdTexts = new[]
            {
                GetText(UIRefKeyConst.HudSkill1CdText),
                GetText(UIRefKeyConst.HudSkill2CdText),
                GetText(UIRefKeyConst.HudSkill3CdText),
                GetText(UIRefKeyConst.HudSkill4CdText),
            };
            for (int index = 0; index < _skillButtons.Length; index++)
            {
                int slotIndex = index;
                AddClickListener(_skillButtons[index], () => CastSkillBySlot(slotIndex));
            }

            // 战斗动作
            AddClickListener(_autoFightButton, OnClickToggleAutoFight);
            AddClickListener(GetButton(UIRefKeyConst.HudDodgeButton), () => WorldApi.DodgeRoll(MmoSceneManager.SelfYaw));

            // 左上角头像框（点击弹出玩家资料与复制 ID）与地图传送/场景工具
            AddClickListener(GetButton(UIRefKeyConst.HudRoleProfileButton), () => UIManager.ShowModal(UIWindowConst.SceneToolsModalUI, 0));
            AddClickListener(GetButton(UIRefKeyConst.HudMap101Button), () => WorldApi.ChangeMap(101));
            AddClickListener(GetButton(UIRefKeyConst.HudMap102Button), () => WorldApi.ChangeMap(102));
            AddClickListener(GetButton(UIRefKeyConst.HudMap103Button), () => WorldApi.ChangeMap(103));
            AddClickListener(GetButton(UIRefKeyConst.HudCrossButton), () => WorldApi.ChangeMap(WorldModel.IsCross ? 101 : 201));
            AddClickListener(GetButton(UIRefKeyConst.HudSceneToolsButton), () => UIManager.ShowModal(UIWindowConst.SceneToolsModalUI, 1));

            // 多频道聊天
            AddClickListener(_chatChannelButton, ChatCtrl.CycleChannel);
            AddClickListener(GetButton(UIRefKeyConst.HudChatSendButton), OnClickSendChat);

            // 12 大独立 MMO 系统专属窗口入口
            AddClickListener(GetButton(UIRefKeyConst.HudBagButton), () => UIManager.ShowModal(UIWindowConst.BagEquipModalUI));
            AddClickListener(GetButton(UIRefKeyConst.HudGrowthButton), () => UIManager.ShowModal(UIWindowConst.GrowthModalUI));
            AddClickListener(GetButton(UIRefKeyConst.HudQuestButton), () => UIManager.ShowModal(UIWindowConst.QuestModalUI));
            AddClickListener(GetButton(UIRefKeyConst.HudDungeonButton), () => UIManager.ShowModal(UIWindowConst.DungeonPvpModalUI));
            AddClickListener(GetButton(UIRefKeyConst.HudGuildButton), () => UIManager.ShowModal(UIWindowConst.GuildModalUI));
            AddClickListener(GetButton(UIRefKeyConst.HudTeamButton), () => UIManager.ShowModal(UIWindowConst.TeamModalUI));
            AddClickListener(GetButton(UIRefKeyConst.HudAuctionButton), () => UIManager.ShowModal(UIWindowConst.AuctionModalUI));
            AddClickListener(GetButton(UIRefKeyConst.HudShopButton), ShopCtrl.OpenModal);
            AddClickListener(GetButton(UIRefKeyConst.HudFriendButton), () => UIManager.ShowModal(UIWindowConst.FriendModalUI));
            AddClickListener(GetButton(UIRefKeyConst.HudMailButton), () => UIManager.ShowModal(UIWindowConst.MailModalUI));
            AddClickListener(GetButton(UIRefKeyConst.HudActivityButton), () => UIManager.ShowModal(UIWindowConst.ActivityModalUI));
            AddClickListener(GetButton(UIRefKeyConst.HudRankButton), () => RankCtrl.OpenModal());
            AddClickListener(GetButton(UIRefKeyConst.HudGmButton), () => UIManager.ShowModal(UIWindowConst.GmModalUI));

            // 选角与登出
            AddClickListener(GetButton(UIRefKeyConst.HudReturnRoleButton), () => LoginApi.ReturnToSelectRole());
            AddClickListener(GetButton(UIRefKeyConst.HudLogoutButton), LoginCtrl.Logout);

            AddEventListener(EventConst.PlayerUpdatedEvent, RefreshHud);
            AddEventListener(EventConst.WorldEnteredEvent, RefreshHud);
            AddEventListener(EventConst.WorldEntitiesChangedEvent, RefreshHud);
            AddEventListener(EventConst.ChatUpdatedEvent, RefreshChat);
            AddEventListener(EventConst.ClockUpdatedEvent, RefreshClock);
        }

        public override void OnShow(object args = null)
        {
            RefreshHud();
            RefreshChat();
            RefreshClock();
        }

        public override void OnUpdate(float dt)
        {
            if (_skillButtons == null) return;
            ClockModel.RefreshNow();
            long nowMs = ClockModel.ClockNow;

            for (int index = 0; index < _skillButtons.Length; index++)
            {
                int skillId = ResolveSkillIdForSlot(index);
                long readyAt = 0L;
                long durationMs = 1000L;
                if (WorldModel.SkillCooldowns.TryGetValue(skillId, out SkillCooldownEntry cdEntry))
                {
                    readyAt = cdEntry.ReadyAtMillis;
                }
                if (WorldModel.SkillCooldownDurations.TryGetValue(skillId, out long cachedDuration) && cachedDuration > 0L)
                {
                    durationMs = cachedDuration;
                }
                else
                {
                    cfg.SkillConfig skillCfg = ConfigManager.GetSkill(skillId);
                    if (skillCfg != null && skillCfg.CdMs > 0) durationMs = skillCfg.CdMs;
                }
                UpdateCooldownVisual(_skillButtons[index], _skillCdFills[index], _skillCdTexts[index], readyAt, durationMs, nowMs);
            }

            UpdateCooldownVisual(
                _dodgeButton,
                _dodgeCdFill,
                _dodgeCdText,
                WorldModel.DodgeReadyAtMillis,
                WorldModel.DodgeCooldownDurationMs > 0L ? WorldModel.DodgeCooldownDurationMs : 1500L,
                nowMs);
        }

        private static void UpdateCooldownVisual(Button button, Image cdFill, Text cdText, long readyAtMs, long totalDurationMs, long nowMs)
        {
            if (cdFill == null || cdText == null) return;
            long remainMs = readyAtMs - nowMs;
            if (remainMs > 0L)
            {
                float ratio = totalDurationMs > 0L ? Mathf.Clamp01((float)remainMs / totalDurationMs) : 1f;
                cdFill.enabled = true;
                cdFill.fillAmount = ratio;
                cdText.text = remainMs >= 1000L ? $"{remainMs / 1000f:0.0}s" : $"{remainMs / 1000f:0.1}s";
                if (button != null)
                {
                    Text label = button.transform.Find("Text")?.GetComponent<Text>();
                    if (label != null) label.color = new Color(label.color.r, label.color.g, label.color.b, 0.25f);
                }
            }
            else if (cdFill.enabled || !string.IsNullOrEmpty(cdText.text))
            {
                cdFill.fillAmount = 0f;
                cdFill.enabled = false;
                cdText.text = string.Empty;
                if (button != null)
                {
                    Text label = button.transform.Find("Text")?.GetComponent<Text>();
                    if (label != null) label.color = new Color(label.color.r, label.color.g, label.color.b, 1f);
                }
            }
        }

        private void OnClickToggleAutoFight()
        {
            AutoFightController.Toggle();
            if (_autoFightButton != null)
            {
                Text label = _autoFightButton.GetComponentInChildren<Text>();
                if (label != null)
                {
                    label.text = AutoFightController.Enabled ? "自动战斗: 开" : "自动战斗: 关";
                }
            }
        }

        private void CastSkillBySlot(int slotIndex)
        {
            int skillId = ResolveSkillIdForSlot(slotIndex);
            Vector3 selfPos = MmoSceneManager.SelfPosition;
            MapEntityBrief target = WorldModel.FindNearestEntity(MapEntityType.EntityMonster, selfPos, 15f);
            long targetId = target != null ? target.EntityId : 0L;
            Vector3 castPos = target != null && target.Pos != null ? new Vector3(target.Pos.X, target.Pos.Y, target.Pos.Z) : selfPos;
            float castYaw = target != null ? Mathf.Atan2(castPos.x - selfPos.x, castPos.z - selfPos.z) : MmoSceneManager.SelfYaw;
            WorldApi.UseSkill(skillId, targetId, castPos.x, castPos.y, castPos.z, castYaw);
        }

        private static int ResolveSkillIdForSlot(int slotIndex)
        {
            if (PlayerModel.Role != null && PlayerModel.Role.Skills != null)
            {
                int targetShortcut = slotIndex + 1;
                SkillSlotEntry bound = PlayerModel.Role.Skills.Find(item => item.ShortcutSlot == targetShortcut);
                if (bound != null)
                {
                    return bound.SkillId;
                }
                if (slotIndex < PlayerModel.Role.Skills.Count)
                {
                    return PlayerModel.Role.Skills[slotIndex].SkillId;
                }
            }
            return PlayerModel.GetPrimaryAttackSkillId();
        }

        private void OnClickSendChat()
        {
            if (_chatInput == null) return;
            string content = FormatUtil.Trim(_chatInput.text);
            if (string.IsNullOrEmpty(content)) return;
            ChatApi.SendChat(ChatModel.ActiveChannel, content);
            _chatInput.text = string.Empty;
        }

        private void RefreshHud()
        {
            if (PlayerModel.Role != null)
            {
                string profName = ConfigManager.GetProfession(PlayerModel.Role.Profession)?.Name ?? "冒险者";
                if (_roleInfoText != null)
                {
                    _roleInfoText.text = $"{PlayerModel.Role.Name} · {profName} Lv.{PlayerModel.Role.Level} | 战力 {PlayerModel.Role.CombatPower}";
                }
                if (_currencyText != null)
                {
                    long gold = PlayerModel.GetCurrency(CurrencyType.CurrencyGold);
                    long diamond = PlayerModel.GetCurrency(CurrencyType.CurrencyDiamond);
                    long bindDiamond = PlayerModel.GetCurrency(CurrencyType.CurrencyBindDiamond);
                    _currencyText.text = $"金币 {FormatUtil.FormatNumber(gold)} | 钻石 {FormatUtil.FormatNumber(diamond)} | 绑钻 {FormatUtil.FormatNumber(bindDiamond)}";
                }
                if (PlayerModel.Role.Skills != null)
                {
                    for (int index = 0; index < _skillButtons.Length; index++)
                    {
                        if (_skillButtons[index] == null) continue;
                        int slotSkillId = ResolveSkillIdForSlot(index);
                        cfg.SkillConfig skillCfg = ConfigManager.GetSkill(slotSkillId);
                        Text btnText = _skillButtons[index].GetComponentInChildren<Text>();
                        if (btnText != null && skillCfg != null)
                        {
                            btnText.text = skillCfg.Name;
                        }
                    }
                }
            }

            if (_mapInfoText != null)
            {
                cfg.MapConfig mapCfg = ConfigManager.GetMap(WorldModel.MapId);
                string mapName = mapCfg != null ? mapCfg.Name : $"Map#{WorldModel.MapId}";
                string tag = WorldModel.IsCross ? "[跨服]" : $"[{PlayerModel.SectorId}服]";
                _mapInfoText.text = $"{tag} {mapName} · {WorldModel.LineId}线 · 视野实体 {WorldModel.Entities.Count}";
            }
        }

        private void RefreshChat()
        {
            string activeTag = ChatModel.GetChannelTag((int)ChatModel.ActiveChannel);
            if (_chatChannelButton != null)
            {
                Text channelLabel = _chatChannelButton.GetComponentInChildren<Text>();
                if (channelLabel != null) channelLabel.text = activeTag;
            }
            if (_chatInput != null && _chatInput.placeholder is Text placeholderText)
            {
                placeholderText.text = $"{activeTag}频道聊天...";
            }
            if (_chatLogText == null || ChatModel.Messages.Count == 0) return;
            StringBuilder builder = new StringBuilder();
            int start = Mathf.Max(0, ChatModel.Messages.Count - 4);
            for (int index = start; index < ChatModel.Messages.Count; index++)
            {
                ChatMessageEntry msg = ChatModel.Messages[index];
                string tag = ChatModel.GetChannelTag(msg.Channel);
                builder.AppendLine($"[{tag}][{msg.SenderName}]: {msg.Content}");
            }
            _chatLogText.text = builder.ToString().TrimEnd();
        }

        private void RefreshClock()
        {
            if (_clockText != null)
            {
                _clockText.text = FormatUtil.FormatTimeShort(ClockModel.ClockNow);
            }
        }
    }
}
