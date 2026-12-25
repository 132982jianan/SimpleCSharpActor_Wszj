using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Modules.World;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.MmoSystems
{
    /*
     功能：MMO 全业务域实时数据缓存与协议路由控制器（驱动背包装备、养成、任务、副本/Boss、公会、组队、拍卖、邮件、活动、GM 独立窗口）。
     */
    public static class MmoSystemsCtrl
    {
        public static GuildDetail MyGuild { get; private set; }
        public static List<GuildSummary> GuildList { get; private set; } = new List<GuildSummary>();
        public static TeamInfo MyTeam { get; private set; }
        public static List<TeamInfo> TeamList { get; private set; } = new List<TeamInfo>();
        public static List<TeamInvitePush> PendingTeamInvites { get; private set; } = new List<TeamInvitePush>();
        public static List<FriendEntry> Friends { get; private set; } = new List<FriendEntry>();
        public static List<FriendEntry> FriendRequests { get; private set; } = new List<FriendEntry>();
        public static List<FriendEntry> FriendBlacklist { get; private set; } = new List<FriendEntry>();
        public static List<FriendEntry> FriendRecommends { get; private set; } = new List<FriendEntry>();
        public static List<AuctionItemEntry> AuctionItems { get; private set; } = new List<AuctionItemEntry>();
        public static List<MailEntry> Mails { get; private set; } = new List<MailEntry>();
        public static List<WorldBossEntry> WorldBosses { get; private set; } = new List<WorldBossEntry>();
        public static List<GmCommandDesc> GmCatalog { get; private set; } = new List<GmCommandDesc>();
        public static string LastGmOutput { get; private set; } = string.Empty;
        public static bool InMatchQueue { get; private set; }

        public static void Init()
        {
            EventBus.On(EventConst.SessionResetEvent, ClearAll);

            // 背包 & 装备
            NetClient.AddMsgListener<BagSortResp>(OnBagSortResp);
            NetClient.AddMsgListener<BagUseItemResp>(OnBagUseItemResp);
            NetClient.AddMsgListener<BagDropItemResp>(OnBagDropItemResp);
            NetClient.AddMsgListener<BagDeleteItemResp>(OnBagDeleteItemResp);
            NetClient.AddMsgListener<BagUpdatePush>(OnBagUpdatePush);
            NetClient.AddMsgListener<EquipWearResp>(OnEquipWearResp);
            NetClient.AddMsgListener<EquipEnhanceResp>(OnEquipEnhanceResp);
            NetClient.AddMsgListener<EquipRefineResp>(OnEquipRefineResp);
            NetClient.AddMsgListener<EquipGemInlayResp>(OnEquipGemInlayResp);
            NetClient.AddMsgListener<EquipDecomposeResp>(OnEquipDecomposeResp);

            // 技能天赋 & 7大养成
            NetClient.AddMsgListener<SkillUpgradeResp>(OnSkillUpgradeResp);
            NetClient.AddMsgListener<SkillEquipSlotResp>(OnSkillEquipSlotResp);
            NetClient.AddMsgListener<SkillTogglePassiveResp>(OnSkillTogglePassiveResp);
            NetClient.AddMsgListener<TalentAllocateResp>(OnTalentAllocateResp);
            NetClient.AddMsgListener<TalentResetResp>(OnTalentResetResp);
            NetClient.AddMsgListener<PetActionResp>(OnPetActionResp);
            NetClient.AddMsgListener<MountActionResp>(OnMountActionResp);
            NetClient.AddMsgListener<WingUpgradeResp>(OnWingUpgradeResp);
            NetClient.AddMsgListener<ArtifactActionResp>(OnArtifactActionResp);
            NetClient.AddMsgListener<FashionEquipResp>(OnFashionEquipResp);
            NetClient.AddMsgListener<TitleEquipResp>(OnTitleEquipResp);
            NetClient.AddMsgListener<AchievementClaimResp>(OnAchievementClaimResp);

            // 任务
            NetClient.AddMsgListener<QuestAcceptResp>(OnQuestAcceptResp);
            NetClient.AddMsgListener<QuestTalkNpcResp>(OnQuestTalkNpcResp);
            NetClient.AddMsgListener<QuestClaimResp>(OnQuestClaimResp);
            NetClient.AddMsgListener<QuestUpdatePush>(OnQuestUpdatePush);

            // 副本/爬塔/匹配/世界Boss
            NetClient.AddMsgListener<DungeonEnterResp>(resp => CheckCode(resp.Code, "正在进入副本..."));
            NetClient.AddMsgListener<DungeonLeaveResp>(resp => CheckCode(resp.Code, "正在离开副本返回主城..."));
            NetClient.AddMsgListener<TowerActionResp>(OnTowerActionResp);
            NetClient.AddMsgListener<MatchStartResp>(resp =>
            {
                if (CheckCode(resp.Code, $"已加入跨服匹配队列（当前排队 {resp.QueuedCount} 人）"))
                {
                    InMatchQueue = true;
                    EventBus.Emit(EventConst.DungeonStateUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<MatchCancelResp>(resp =>
            {
                if (CheckCode(resp.Code, "已取消匹配"))
                {
                    InMatchQueue = false;
                    EventBus.Emit(EventConst.DungeonStateUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<MatchSuccessPush>(push =>
            {
                InMatchQueue = false;
                ToastManager.Show($"匹配成功！即将传送至副本 #{push.TargetMapId}", ToastKindConst.Ok);
                EventBus.Emit(EventConst.DungeonStateUpdatedEvent);
            });
            NetClient.AddMsgListener<WorldBossListResp>(resp =>
            {
                if (resp.Code == ErrorCode.ErrOk)
                {
                    WorldBosses = resp.Bosses ?? new List<WorldBossEntry>();
                    EventBus.Emit(EventConst.DungeonStateUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<WorldBossStatusPush>(push =>
            {
                WorldModel.LatestBossStatus = push;
                for (int index = 0; index < WorldBosses.Count; index++)
                {
                    if (WorldBosses[index].BossId == push.BossId)
                    {
                        WorldBosses[index].Alive = push.Hp > 0;
                        WorldBosses[index].HpPercent = push.MaxHp > 0 ? (int)((long)push.Hp * 100L / push.MaxHp) : 0;
                        break;
                    }
                }
                EventBus.Emit(EventConst.DungeonStateUpdatedEvent);
            });
            NetClient.AddMsgListener<ArenaSettlePush>(push =>
                ToastManager.Show(push.Victory ? $"竞技场胜利！积分 +{push.ScoreDelta} (当前 {push.NewScore})" : $"竞技场惜败 积分 {push.ScoreDelta}", push.Victory ? ToastKindConst.Ok : ToastKindConst.Info));

            // 公会
            NetClient.AddMsgListener<GuildListResp>(resp =>
            {
                if (CheckCode(resp.Code))
                {
                    MyGuild = resp.MyGuild;
                    GuildList = resp.Guilds ?? new List<GuildSummary>();
                    EventBus.Emit(EventConst.GuildUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<GuildCreateResp>(resp =>
            {
                if (CheckCode(resp.Code, "公会创建成功！"))
                {
                    MyGuild = resp.Guild;
                    EventBus.Emit(EventConst.GuildUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<GuildJoinResp>(resp =>
            {
                if (CheckCode(resp.Code, resp.PendingApproval ? "入盟申请已提交" : "已加入公会！"))
                {
                    if (resp.Guild != null) MyGuild = resp.Guild;
                    EventBus.Emit(EventConst.GuildUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<GuildLeaveResp>(resp =>
            {
                if (CheckCode(resp.Code, "已退出公会"))
                {
                    MyGuild = null;
                    RequestGuildList();
                }
            });
            NetClient.AddMsgListener<GuildManageResp>(resp =>
            {
                if (CheckCode(resp.Code, "公会管理操作成功"))
                {
                    if (resp.Guild != null) MyGuild = resp.Guild;
                    EventBus.Emit(EventConst.GuildUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<GuildDonateResp>(resp =>
            {
                if (CheckCode(resp.Code, $"公会捐献成功！获得贡献 +{resp.ContribGained}"))
                {
                    RequestGuildList();
                }
            });
            NetClient.AddMsgListener<GuildTechUpgradeResp>(resp =>
            {
                if (CheckCode(resp.Code, $"公会科技已升至 Lv.{resp.NewLevel}"))
                {
                    RequestGuildList();
                }
            });
            NetClient.AddMsgListener<GuildUpdatePush>(push =>
            {
                MyGuild = push.Guild;
                EventBus.Emit(EventConst.GuildUpdatedEvent);
            });

            // 跨服组队
            NetClient.AddMsgListener<TeamListResp>(resp =>
            {
                if (CheckCode(resp.Code))
                {
                    MyTeam = resp.MyTeam;
                    TeamList = resp.Teams ?? new List<TeamInfo>();
                    EventBus.Emit(EventConst.TeamUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<TeamCreateResp>(resp =>
            {
                if (CheckCode(resp.Code, "跨服队伍创建成功！"))
                {
                    MyTeam = resp.Team;
                    EventBus.Emit(EventConst.TeamUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<TeamJoinResp>(resp =>
            {
                if (CheckCode(resp.Code, "已加入队伍！"))
                {
                    MyTeam = resp.Team;
                    EventBus.Emit(EventConst.TeamUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<TeamLeaveResp>(resp =>
            {
                if (CheckCode(resp.Code, "已离开队伍"))
                {
                    MyTeam = null;
                    RequestTeamList();
                }
            });
            NetClient.AddMsgListener<TeamManageResp>(resp =>
            {
                if (CheckCode(resp.Code, "队伍操作成功"))
                {
                    if (resp.Team != null && resp.Team.TeamId > 0L)
                    {
                        MyTeam = resp.Team;
                        PendingTeamInvites.Clear();
                    }
                    EventBus.Emit(EventConst.TeamUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<TeamUpdatePush>(push =>
            {
                MyTeam = push.Team;
                EventBus.Emit(EventConst.TeamUpdatedEvent);
            });
            NetClient.AddMsgListener<TeamInvitePush>(push =>
            {
                PendingTeamInvites.RemoveAll(item => item.TeamId == push.TeamId);
                PendingTeamInvites.Add(push);
                ToastManager.Show($"收到 {push.InviterName} 的组队邀请（队伍 #{push.TeamId}），可在组队界面处理", ToastKindConst.Info);
                EventBus.Emit(EventConst.TeamUpdatedEvent);
            });

            // 拍卖行
            NetClient.AddMsgListener<AuctionListResp>(resp =>
            {
                if (CheckCode(resp.Code))
                {
                    AuctionItems = resp.Items ?? new List<AuctionItemEntry>();
                    EventBus.Emit(EventConst.AuctionUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<AuctionSellResp>(resp =>
            {
                if (CheckCode(resp.Code, "物品已成功上架拍卖行！"))
                {
                    RequestAuctionList();
                    RequestBagSort();
                }
            });
            NetClient.AddMsgListener<AuctionBidOrBuyResp>(resp =>
            {
                if (CheckCode(resp.Code, resp.DealClosed ? "成交！物品已发往您的邮箱" : "竞价成功！"))
                {
                    RequestAuctionList();
                }
            });
            NetClient.AddMsgListener<AuctionCancelResp>(resp =>
            {
                if (CheckCode(resp.Code, "拍品已下架，物品已通过邮件退回"))
                {
                    RequestAuctionList();
                }
            });

            // 好友与黑名单
            NetClient.AddMsgListener<FriendListResp>(resp =>
            {
                if (CheckCode(resp.Code))
                {
                    Friends = resp.Friends ?? new List<FriendEntry>();
                    FriendRequests = resp.Requests ?? new List<FriendEntry>();
                    FriendBlacklist = resp.Blacklist ?? new List<FriendEntry>();
                    FriendRecommends = resp.Recommends ?? new List<FriendEntry>();
                    EventBus.Emit(EventConst.FriendUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<FriendActionResp>(resp =>
            {
                string okTip = resp.Intimacy > 0 ? $"操作成功！当前好感度 {resp.Intimacy}" : "好友操作成功！";
                if (CheckCode(resp.Code, okTip))
                {
                    if (resp.TargetRoleId > 0L)
                    {
                        FriendRecommends.RemoveAll(item => item.RoleId == resp.TargetRoleId);
                        EventBus.Emit(EventConst.FriendUpdatedEvent);
                    }
                    RequestFriendList();
                }
            });

            // 邮件与运营活动
            NetClient.AddMsgListener<MailListResp>(resp =>
            {
                if (CheckCode(resp.Code))
                {
                    Mails = resp.Mails ?? new List<MailEntry>();
                    EventBus.Emit(EventConst.MailUpdatedEvent);
                }
            });
            NetClient.AddMsgListener<MailClaimResp>(resp =>
            {
                if (CheckCode(resp.Code, $"成功领取 {resp.ClaimedIds?.Count ?? 0} 封邮件附件！"))
                {
                    RequestMailList();
                    RequestBagSort();
                }
            });
            NetClient.AddMsgListener<MailDeleteResp>(resp =>
            {
                if (CheckCode(resp.Code, $"已清理 {resp.DeletedIds?.Count ?? 0} 封已领邮件"))
                {
                    RequestMailList();
                }
            });
            NetClient.AddMsgListener<MailNewPush>(push =>
            {
                ToastManager.Show($"收到新邮件：{push.Mail?.Title}", ToastKindConst.Info);
                RequestMailList();
            });
            NetClient.AddMsgListener<ActivityClaimResp>(resp =>
            {
                if (CheckCode(resp.Code, "活动奖励领取成功！"))
                {
                    if (PlayerModel.Role != null)
                    {
                        if (resp.ActivityType == 1)
                        {
                            PlayerModel.Role.TodaySigned = true;
                            PlayerModel.Role.SignInDays++;
                        }
                        else if (resp.ActivityType == 2 || resp.ActivityType == 3 || resp.ActivityType == 4)
                        {
                            string claimKey = $"{resp.ActivityType}:{resp.TargetId}";
                            if (PlayerModel.Role.ClaimedActivities == null)
                            {
                                PlayerModel.Role.ClaimedActivities = new List<string>();
                            }
                            if (!PlayerModel.Role.ClaimedActivities.Contains(claimKey))
                            {
                                PlayerModel.Role.ClaimedActivities.Add(claimKey);
                            }
                        }
                    }
                    EventBus.Emit(EventConst.PlayerUpdatedEvent);
                }
            });

            // 分类 GM
            NetClient.AddMsgListener<GmListResp>(resp =>
            {
                if (resp.Code == ErrorCode.ErrOk)
                {
                    GmCatalog = resp.Commands ?? new List<GmCommandDesc>();
                    EventBus.Emit(EventConst.GmOutputEvent, LastGmOutput);
                }
            });
            NetClient.AddMsgListener<GmCommandResp>(resp =>
            {
                LastGmOutput = resp.Code == ErrorCode.ErrOk ? resp.Output : ErrorText.Get(resp.Code);
                ToastManager.Show(LastGmOutput, resp.Code == ErrorCode.ErrOk ? ToastKindConst.Ok : ToastKindConst.Error);
                EventBus.Emit(EventConst.GmOutputEvent, LastGmOutput);
            });
        }

        private static void ClearAll()
        {
            MyGuild = null;
            GuildList.Clear();
            MyTeam = null;
            TeamList.Clear();
            PendingTeamInvites.Clear();
            Friends.Clear();
            FriendRequests.Clear();
            FriendBlacklist.Clear();
            FriendRecommends.Clear();
            AuctionItems.Clear();
            Mails.Clear();
            WorldBosses.Clear();
            InMatchQueue = false;
            LastGmOutput = string.Empty;
        }

        private static bool CheckCode(ErrorCode code, string okToast = null)
        {
            if (code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(code), ToastKindConst.Error);
                return false;
            }
            if (!string.IsNullOrEmpty(okToast))
            {
                ToastManager.Show(okToast, ToastKindConst.Ok);
            }
            return true;
        }

        private static void UpdateRolePower(long newPower)
        {
            if (PlayerModel.Role != null && newPower > 0L)
            {
                PlayerModel.Role.CombatPower = newPower;
                EventBus.Emit(EventConst.PlayerUpdatedEvent);
            }
        }

        private static void OnBagSortResp(BagSortResp resp)
        {
            if (CheckCode(resp.Code) && PlayerModel.Role != null)
            {
                PlayerModel.Role.BagItems = resp.Items ?? new List<ItemData>();
                EventBus.Emit(EventConst.BagUpdatedEvent);
            }
        }

        private static void OnBagUseItemResp(BagUseItemResp resp)
        {
            if (CheckCode(resp.Code, "使用道具成功！"))
            {
                RequestBagSort();
            }
        }

        private static void OnBagDropItemResp(BagDropItemResp resp)
        {
            if (CheckCode(resp.Code, "道具已丢弃至当前地面"))
            {
                RequestBagSort();
            }
        }

        private static void OnBagDeleteItemResp(BagDeleteItemResp resp)
        {
            if (CheckCode(resp.Code, "道具已销毁"))
            {
                RequestBagSort();
            }
        }

        private static void OnBagUpdatePush(BagUpdatePush push)
        {
            if (PlayerModel.Role == null) return;
            List<ItemData> bag = PlayerModel.Role.BagItems;
            if (push.RemovedUids != null)
            {
                for (int i = 0; i < push.RemovedUids.Count; i++)
                {
                    long uid = push.RemovedUids[i];
                    bag.RemoveAll(item => item.Uid == uid);
                }
            }
            if (push.ChangedItems != null)
            {
                for (int i = 0; i < push.ChangedItems.Count; i++)
                {
                    ItemData changed = push.ChangedItems[i];
                    int idx = bag.FindIndex(item => item.Uid == changed.Uid);
                    if (idx >= 0) bag[idx] = changed;
                    else bag.Add(changed);
                }
            }
            EventBus.Emit(EventConst.BagUpdatedEvent);
        }

        private static void OnEquipWearResp(EquipWearResp resp)
        {
            if (!CheckCode(resp.Code, "装备变更成功！")) return;
            if (PlayerModel.Role != null && resp.SlotData != null)
            {
                int idx = PlayerModel.Role.EquipSlots.FindIndex(slot => slot.Slot == resp.SlotData.Slot);
                if (idx >= 0) PlayerModel.Role.EquipSlots[idx] = resp.SlotData;
                else PlayerModel.Role.EquipSlots.Add(resp.SlotData);
            }
            UpdateRolePower(resp.CombatPower);
            RequestBagSort();
        }

        private static void OnEquipEnhanceResp(EquipEnhanceResp resp)
        {
            if (!CheckCode(resp.Code, $"强化成功！部位强化 +{resp.NewEnhanceLevel}")) return;
            if (PlayerModel.Role != null)
            {
                EquipSlotData slot = PlayerModel.Role.EquipSlots.Find(item => item.Slot == resp.Slot);
                if (slot != null) slot.EnhanceLevel = resp.NewEnhanceLevel;
            }
            UpdateRolePower(resp.CombatPower);
            EventBus.Emit(EventConst.BagUpdatedEvent);
        }

        private static void OnEquipRefineResp(EquipRefineResp resp)
        {
            if (!CheckCode(resp.Code, $"精炼成功！部位精炼 +{resp.NewRefineLevel}")) return;
            if (PlayerModel.Role != null)
            {
                EquipSlotData slot = PlayerModel.Role.EquipSlots.Find(item => item.Slot == resp.Slot);
                if (slot != null && slot.Equip != null) slot.Equip.RefineLevel = resp.NewRefineLevel;
            }
            UpdateRolePower(resp.CombatPower);
            EventBus.Emit(EventConst.BagUpdatedEvent);
        }

        private static void OnEquipGemInlayResp(EquipGemInlayResp resp)
        {
            if (!CheckCode(resp.Code, "宝石槽位已更新！")) return;
            if (PlayerModel.Role != null && resp.SlotData != null)
            {
                int idx = PlayerModel.Role.EquipSlots.FindIndex(slot => slot.Slot == resp.SlotData.Slot);
                if (idx >= 0) PlayerModel.Role.EquipSlots[idx] = resp.SlotData;
                else PlayerModel.Role.EquipSlots.Add(resp.SlotData);
            }
            UpdateRolePower(resp.CombatPower);
            RequestBagSort();
            EventBus.Emit(EventConst.BagUpdatedEvent);
        }

        private static void OnEquipDecomposeResp(EquipDecomposeResp resp)
        {
            if (CheckCode(resp.Code, "装备分解成功，已获得强化材料！"))
            {
                RequestBagSort();
            }
        }

        private static void OnSkillUpgradeResp(SkillUpgradeResp resp)
        {
            if (!CheckCode(resp.Code, $"技能已升级至 Lv.{resp.NewLevel}")) return;
            if (PlayerModel.Role != null)
            {
                SkillSlotEntry entry = PlayerModel.Role.Skills.Find(item => item.SkillId == resp.SkillId);
                if (entry != null) entry.Level = resp.NewLevel;
            }
            EventBus.Emit(EventConst.PlayerUpdatedEvent);
        }

        private static void OnSkillEquipSlotResp(SkillEquipSlotResp resp)
        {
            if (!CheckCode(resp.Code, "技能快捷栏装配成功！")) return;
            if (PlayerModel.Role != null && resp.Skills != null)
            {
                PlayerModel.Role.Skills = resp.Skills;
            }
            EventBus.Emit(EventConst.PlayerUpdatedEvent);
        }

        private static void OnSkillTogglePassiveResp(SkillTogglePassiveResp resp)
        {
            if (!CheckCode(resp.Code, resp.Enabled ? "被动/光环技能已开启" : "被动/光环技能已关闭")) return;
            if (PlayerModel.Role != null)
            {
                SkillSlotEntry entry = PlayerModel.Role.Skills.Find(item => item.SkillId == resp.SkillId);
                if (entry != null) entry.PassiveEnabled = resp.Enabled;
            }
            EventBus.Emit(EventConst.PlayerUpdatedEvent);
        }

        private static void OnTalentAllocateResp(TalentAllocateResp resp)
        {
            if (!CheckCode(resp.Code, $"天赋加点成功！Lv.{resp.NewRank}")) return;
            if (PlayerModel.Role != null)
            {
                PlayerModel.Role.TalentPoints = resp.RemainPoints;
                IntPair existing = PlayerModel.Role.Talents.Find(item => item.Key == resp.TalentId);
                if (existing != null) existing.Value = resp.NewRank;
                else PlayerModel.Role.Talents.Add(new IntPair { Key = resp.TalentId, Value = resp.NewRank });
            }
            EventBus.Emit(EventConst.PlayerUpdatedEvent);
        }

        private static void OnTalentResetResp(TalentResetResp resp)
        {
            if (!CheckCode(resp.Code, $"天赋已重置，返还 {resp.RemainPoints} 点天赋")) return;
            if (PlayerModel.Role != null)
            {
                PlayerModel.Role.TalentPoints = resp.RemainPoints;
                PlayerModel.Role.Talents.Clear();
            }
            EventBus.Emit(EventConst.PlayerUpdatedEvent);
        }

        private static void OnPetActionResp(PetActionResp resp)
        {
            if (!CheckCode(resp.Code, "宠物操作成功！")) return;
            if (PlayerModel.Role != null && resp.Pet != null)
            {
                int idx = PlayerModel.Role.Pets.FindIndex(item => item.PetId == resp.Pet.PetId);
                if (idx >= 0) PlayerModel.Role.Pets[idx] = resp.Pet;
                else PlayerModel.Role.Pets.Add(resp.Pet);
            }
            UpdateRolePower(resp.CombatPower);
        }

        private static void OnMountActionResp(MountActionResp resp)
        {
            if (!CheckCode(resp.Code, resp.Mounted ? "已骑乘坐骑！" : "坐骑操作成功！")) return;
            if (PlayerModel.Role != null)
            {
                PlayerModel.Role.MountId = resp.MountId;
                PlayerModel.Role.MountLevel = resp.MountLevel;
                PlayerModel.Role.Mounted = resp.Mounted;
            }
            UpdateRolePower(resp.CombatPower);
        }

        private static void OnWingUpgradeResp(WingUpgradeResp resp)
        {
            if (!CheckCode(resp.Code, $"翅膀进阶成功！当前 {resp.WingLevel} 阶")) return;
            if (PlayerModel.Role != null) PlayerModel.Role.WingLevel = resp.WingLevel;
            UpdateRolePower(resp.CombatPower);
        }

        private static void OnArtifactActionResp(ArtifactActionResp resp)
        {
            if (!CheckCode(resp.Code, $"神器操作成功！Lv.{resp.ArtifactLevel}")) return;
            if (PlayerModel.Role != null)
            {
                PlayerModel.Role.ArtifactId = resp.ArtifactId;
                PlayerModel.Role.ArtifactLevel = resp.ArtifactLevel;
            }
            UpdateRolePower(resp.CombatPower);
        }

        private static void OnFashionEquipResp(FashionEquipResp resp)
        {
            if (!CheckCode(resp.Code, "时装外观已更新！")) return;
            if (PlayerModel.Role != null)
            {
                PlayerModel.Role.FashionId = resp.FashionId;
                if (resp.FashionId > 0 && !PlayerModel.Role.UnlockedFashions.Contains(resp.FashionId))
                {
                    PlayerModel.Role.UnlockedFashions.Add(resp.FashionId);
                }
            }
            UpdateRolePower(resp.CombatPower);
        }

        private static void OnTitleEquipResp(TitleEquipResp resp)
        {
            if (!CheckCode(resp.Code, "称号佩戴已更新！")) return;
            if (PlayerModel.Role != null) PlayerModel.Role.TitleId = resp.TitleId;
            UpdateRolePower(resp.CombatPower);
        }

        private static void OnAchievementClaimResp(AchievementClaimResp resp)
        {
            if (!CheckCode(resp.Code, "成就奖励领取成功！")) return;
            if (PlayerModel.Role != null)
            {
                IntPair pair = PlayerModel.Role.Achievements.Find(item => item.Key == resp.AchievementId);
                if (pair != null) pair.Value = 2;
            }
            EventBus.Emit(EventConst.PlayerUpdatedEvent);
        }

        private static void OnQuestAcceptResp(QuestAcceptResp resp)
        {
            if (!CheckCode(resp.Code, "已接取新任务！")) return;
            if (resp.Quest != null)
            {
                ApplyQuestUpdates(new List<QuestEntry> { resp.Quest });
            }
        }

        private static void OnQuestTalkNpcResp(QuestTalkNpcResp resp)
        {
            if (!CheckCode(resp.Code, "已完成 NPC 对话！")) return;
            ApplyQuestUpdates(resp.Updated);
        }

        private static void OnQuestClaimResp(QuestClaimResp resp)
        {
            if (!CheckCode(resp.Code, "任务奖励领取成功！")) return;
            if (PlayerModel.Role != null)
            {
                QuestEntry done = PlayerModel.Role.Quests.Find(item => item.QuestId == resp.QuestId);
                if (done != null) done.State = 3;
                if (resp.NextQuestId > 0 && !PlayerModel.Role.Quests.Exists(item => item.QuestId == resp.NextQuestId))
                {
                    PlayerModel.Role.Quests.Add(new QuestEntry { QuestId = resp.NextQuestId, Progress = 0, State = 1 });
                }
            }
            EventBus.Emit(EventConst.QuestUpdatedEvent);
        }

        private static void OnQuestUpdatePush(QuestUpdatePush push)
        {
            ApplyQuestUpdates(push.Quests);
        }

        private static void ApplyQuestUpdates(List<QuestEntry> updated)
        {
            if (PlayerModel.Role == null || updated == null) return;
            for (int index = 0; index < updated.Count; index++)
            {
                QuestEntry item = updated[index];
                int existing = PlayerModel.Role.Quests.FindIndex(q => q.QuestId == item.QuestId);
                if (existing >= 0) PlayerModel.Role.Quests[existing] = item;
                else PlayerModel.Role.Quests.Add(item);
            }
            EventBus.Emit(EventConst.QuestUpdatedEvent);
        }

        private static void OnTowerActionResp(TowerActionResp resp)
        {
            if (!CheckCode(resp.Code, $"爬塔操作成功（最高 {resp.MaxClearedFloor} 层）")) return;
            if (PlayerModel.Role != null) PlayerModel.Role.TowerMaxFloor = resp.MaxClearedFloor;
            EventBus.Emit(EventConst.DungeonStateUpdatedEvent);
        }

        // ==================== 上行请求便捷方法 ====================
        public static bool RequestBagSort() { return NetClient.Send(new BagSortReq()); }
        public static bool RequestGuildList(string keyword = "") { return NetClient.Send(new GuildListReq { Keyword = keyword ?? string.Empty }); }
        public static bool RequestTeamList(int dungeonId = 0) { return NetClient.Send(new TeamListReq { TargetDungeonId = dungeonId }); }
        public static bool RequestFriendList() { return NetClient.Send(new FriendListReq()); }
        public static bool SendFriendAction(int actionType, long targetRoleId) { return NetClient.Send(new FriendActionReq { ActionType = actionType, TargetRoleId = targetRoleId }); }
        public static bool RequestAuctionList(int category = 0, bool onlyMine = false) { return NetClient.Send(new AuctionListReq { Category = category, OnlyMine = onlyMine }); }
        public static bool RequestMailList() { return NetClient.Send(new MailListReq()); }
        public static bool RequestWorldBossList() { return NetClient.Send(new WorldBossListReq()); }
        public static bool RequestGmList() { return NetClient.Send(new GmListReq()); }
        public static bool SendGm(string commandLine) { return NetClient.Send(new GmCommandReq { CommandLine = commandLine ?? string.Empty }); }
    }
}
