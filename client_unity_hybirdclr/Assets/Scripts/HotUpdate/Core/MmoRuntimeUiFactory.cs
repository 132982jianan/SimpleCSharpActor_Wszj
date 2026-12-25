using SimpleRustActor.AOT.Core;
using SimpleRustActor.HotUpdate.Constant;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Core
{
    /*
     功能：3D Action MMORPG 统一 UI 视图工厂（支持全部 15 个独立 MMO 系统窗口，9-Slice 圆角暗金描边 + 可滚动列表 + 自动中文字体兜底）。
     */
    public static class MmoRuntimeUiFactory
    {
        private static readonly Color ColPanel = new Color(0.07f, 0.10f, 0.17f, 0.90f);
        private static readonly Color ColCard = new Color(0.10f, 0.14f, 0.23f, 0.88f);
        private static readonly Color ColInput = new Color(0.05f, 0.08f, 0.14f, 0.98f);
        private static readonly Color ColGoldBorder = new Color(0.92f, 0.68f, 0.22f, 0.55f);
        private static readonly Color ColGold = new Color(0.94f, 0.65f, 0.14f, 1f);
        private static readonly Color ColBlue = new Color(0.16f, 0.50f, 0.88f, 1f);
        private static readonly Color ColEmerald = new Color(0.14f, 0.68f, 0.45f, 1f);
        private static readonly Color ColPurple = new Color(0.52f, 0.28f, 0.82f, 1f);
        private static readonly Color ColDanger = new Color(0.76f, 0.22f, 0.24f, 1f);
        private static readonly Color ColGhost = new Color(0.18f, 0.23f, 0.34f, 0.94f);
        private static readonly Color ColTextPrimary = new Color(0.96f, 0.97f, 1f, 1f);
        private static readonly Color ColTextMuted = new Color(0.68f, 0.76f, 0.88f, 1f);
        private static readonly Color ColTextDark = new Color(0.08f, 0.09f, 0.12f, 1f);

        private static Sprite _roundedRect;
        private static Sprite _roundedPill;

        private static Sprite RoundedRect
        {
            get
            {
                if (_roundedRect == null) _roundedRect = Resources.Load<Sprite>("UI/RoundedRect12");
                return _roundedRect;
            }
        }

        private static Sprite RoundedPill
        {
            get
            {
                if (_roundedPill == null) _roundedPill = Resources.Load<Sprite>("UI/RoundedPill");
                return _roundedPill;
            }
        }

        public static GameObject CreateWindow(string windowName)
        {
            EnsureEventSystem();

            GameObject created;
            switch (windowName)
            {
                case UIWindowConst.LoginUI:
                    created = BuildLoginUI();
                    break;
                case UIWindowConst.RoleSelectUI:
                    created = BuildRoleSelectUI();
                    break;
                case UIWindowConst.WorldHudUI:
                    created = BuildWorldHudUI();
                    break;
                case UIWindowConst.BagEquipModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.BagEquipModalUI, "背包与装备打造");
                    break;
                case UIWindowConst.GrowthModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.GrowthModalUI, "角色养成体系");
                    break;
                case UIWindowConst.QuestModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.QuestModalUI, "任务日志");
                    break;
                case UIWindowConst.DungeonPvpModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.DungeonPvpModalUI, "副本 · 爬塔 · 跨服竞技 · 世界 Boss");
                    break;
                case UIWindowConst.GuildModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.GuildModalUI, "公会系统");
                    break;
                case UIWindowConst.TeamModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.TeamModalUI, "跨服组队大厅");
                    break;
                case UIWindowConst.FriendModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.FriendModalUI, "好友系统");
                    break;
                case UIWindowConst.AuctionModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.AuctionModalUI, "拍卖行");
                    break;
                case UIWindowConst.ShopModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.ShopModalUI, "多页签商城");
                    break;
                case UIWindowConst.MailModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.MailModalUI, "个人邮箱");
                    break;
                case UIWindowConst.ActivityModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.ActivityModalUI, "精彩活动中心");
                    break;
                case UIWindowConst.RankModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.RankModalUI, "全服多维排行榜");
                    break;
                case UIWindowConst.GmModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.GmModalUI, "开发者 GM 调试台");
                    break;
                case UIWindowConst.SceneToolsModalUI:
                    created = BuildTabbedModalUI(UIWindowConst.SceneToolsModalUI, "角色信息与场景工具");
                    break;
                case UIWindowConst.WaitingUI:
                    created = BuildWaitingUI();
                    break;
                default:
                    return null;
            }

            FontManager.ApplyFallbackFont(created);
            return created;
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current == null && Object.FindObjectOfType<EventSystem>() == null)
            {
                GameObject esObj = new GameObject("EventSystem");
                esObj.AddComponent<EventSystem>();
                esObj.AddComponent<StandaloneInputModule>();
                Object.DontDestroyOnLoad(esObj);
            }
        }

        private static GameObject BuildLoginUI()
        {
            GameObject root = CreateWindowRoot(UIWindowConst.LoginUI, out UIReferenceCollector collector);
            CreateFullBackdrop(root.transform, new Color(0.05f, 0.08f, 0.14f, 1f));

            GameObject card = CreatePanel(root.transform, "LoginCard", new Vector2(560f, 520f), ColPanel);
            card.GetComponent<RectTransform>().anchoredPosition = Vector2.zero;
            CreateText(card.transform, "Badge", "SimpleCSharpActor · .NET 8 Actor 集群 + Unity HybridCLR", 13, ColGold, new Vector2(0f, 215f), new Vector2(490f, 28f));
            CreateText(card.transform, "MainTitle", "武神纪元 · 3D Action MMORPG", 30, ColTextPrimary, new Vector2(0f, 172f), new Vector2(500f, 44f));
            CreateText(card.transform, "SubTitle", "4 职业动作战斗 · 单库多区服 · 零快照极简直连跨服 · Center 全局公会拍卖", 13, ColTextMuted, new Vector2(0f, 134f), new Vector2(500f, 24f));

            Text sectorStatus = CreateText(card.transform, "SectorStatus", "当前选择：1服 晨曦1服 (ws://127.0.0.1:20100/ws)", 14, ColGold, new Vector2(0f, 88f), new Vector2(480f, 26f));
            Button sec1Btn = CreateButton(card.transform, "Sector1Btn", "1服 · 晨曦1服", new Vector2(-150f, 48f), new Vector2(150f, 38f), ColBlue, ColTextPrimary, out _);
            Button sec2Btn = CreateButton(card.transform, "Sector2Btn", "2服 · 苍穹2服", new Vector2(10f, 48f), new Vector2(150f, 38f), ColGhost, ColTextPrimary, out _);
            Button refreshBtn = CreateButton(card.transform, "RefreshServerBtn", "刷新区服", new Vector2(170f, 48f), new Vector2(110f, 38f), ColEmerald, ColTextPrimary, out _);

            CreateText(card.transform, "AccountLabel", "冒险者账号名（调试登录）", 14, ColTextMuted, new Vector2(-110f, -2f), new Vector2(240f, 24f), TextAnchor.MiddleLeft);
            InputField accountInput = CreateInput(card.transform, "AccountInput", "请输入账号名（如 hero1）", new Vector2(0f, -36f), new Vector2(440f, 44f));

            CreateText(card.transform, "PortalLabel", "Portal 入口服地址（默认 http://127.0.0.1:20000）", 14, ColTextMuted, new Vector2(-60f, -84f), new Vector2(340f, 24f), TextAnchor.MiddleLeft);
            InputField portalInput = CreateInput(card.transform, "PortalInput", "http://127.0.0.1:20000", new Vector2(0f, -118f), new Vector2(440f, 44f));

            Button loginBtn = CreateButton(card.transform, "LoginBtn", "连接区服 · 进入选角", new Vector2(0f, -192f), new Vector2(440f, 52f), ColGold, ColTextDark, out Text loginBtnText);

            collector.SetEntry(UIRefKeyConst.SectorStatusText, sectorStatus);
            collector.SetEntry(UIRefKeyConst.Sector1Button, sec1Btn);
            collector.SetEntry(UIRefKeyConst.Sector2Button, sec2Btn);
            collector.SetEntry(UIRefKeyConst.RefreshServerButton, refreshBtn);
            collector.SetEntry(UIRefKeyConst.AccountInput, accountInput);
            collector.SetEntry(UIRefKeyConst.PortalInput, portalInput);
            collector.SetEntry(UIRefKeyConst.LoginButton, loginBtn);
            collector.SetEntry(UIRefKeyConst.LoginButtonText, loginBtnText);
            return root;
        }

        private static GameObject BuildRoleSelectUI()
        {
            GameObject root = CreateWindowRoot(UIWindowConst.RoleSelectUI, out UIReferenceCollector collector);

            GameObject topHeader = CreatePanel(root.transform, "RoleTopHeader", new Vector2(1220f, 58f), ColPanel);
            topHeader.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 322f);
            Text sectorTitle = CreateText(topHeader.transform, "SectorTitle", "选角大厅 · 1服 晨曦1服", 22, ColGold, new Vector2(-240f, 0f), new Vector2(680f, 36f), TextAnchor.MiddleLeft);
            Button backBtn = CreateButton(topHeader.transform, "BackToLoginBtn", "返回登录", new Vector2(520f, 0f), new Vector2(120f, 36f), ColGhost, ColTextPrimary, out _);

            GameObject leftCard = CreatePanel(root.transform, "LeftCard", new Vector2(360f, 540f), ColPanel);
            leftCard.GetComponent<RectTransform>().anchoredPosition = new Vector2(-440f, -24f);
            CreateText(leftCard.transform, "LeftTitle", "本区已有角色（最多 4 个）", 16, ColGold, new Vector2(0f, 236f), new Vector2(320f, 30f));

            GameObject listContent = new GameObject("RoleListContent", typeof(RectTransform), typeof(VerticalLayoutGroup));
            listContent.transform.SetParent(leftCard.transform, false);
            RectTransform listRect = listContent.GetComponent<RectTransform>();
            listRect.anchoredPosition = new Vector2(0f, -15f);
            listRect.sizeDelta = new Vector2(330f, 440f);
            VerticalLayoutGroup vlg = listContent.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.childControlHeight = false;
            vlg.childControlWidth = false;
            vlg.childForceExpandHeight = false;
            vlg.childForceExpandWidth = false;

            GameObject roleTemplate = CreatePanel(listContent.transform, "RoleItemTemplate", new Vector2(330f, 70f), ColCard);
            CreateText(roleTemplate.transform, "RoleLabel", "苍穹剑圣 · 战士 Lv.1", 14, ColTextPrimary, new Vector2(-62f, 0f), new Vector2(184f, 48f), TextAnchor.MiddleLeft);
            CreateButton(roleTemplate.transform, "EnterBtn", "进游戏", new Vector2(66f, 0f), new Vector2(70f, 34f), ColGold, ColTextDark, out _);
            CreateButton(roleTemplate.transform, "DeleteBtn", "删", new Vector2(130f, 0f), new Vector2(44f, 34f), ColDanger, ColTextPrimary, out _);
            roleTemplate.SetActive(false);

            GameObject rightCard = CreatePanel(root.transform, "RightCard", new Vector2(400f, 540f), ColPanel);
            rightCard.GetComponent<RectTransform>().anchoredPosition = new Vector2(420f, -24f);
            CreateText(rightCard.transform, "RightTitle", "创建新角色 · 四大经典职业", 16, ColGold, new Vector2(0f, 236f), new Vector2(360f, 30f));

            Button p1 = CreateButton(rightCard.transform, "Prof1Btn", "1. 战士", new Vector2(-92f, 165f), new Vector2(168f, 44f), ColGold, ColTextDark, out _);
            Button p2 = CreateButton(rightCard.transform, "Prof2Btn", "2. 法师", new Vector2(92f, 165f), new Vector2(168f, 44f), ColGhost, ColTextPrimary, out _);
            Button p3 = CreateButton(rightCard.transform, "Prof3Btn", "3. 刺客", new Vector2(-92f, 110f), new Vector2(168f, 44f), ColGhost, ColTextPrimary, out _);
            Button p4 = CreateButton(rightCard.transform, "Prof4Btn", "4. 弓手", new Vector2(92f, 110f), new Vector2(168f, 44f), ColGhost, ColTextPrimary, out _);

            Text profDesc = CreateText(rightCard.transform, "ProfDesc", "战士：高血高防近战突进，烈焰三连斩 + 旋风斩 + 战神护盾！", 14, ColTextMuted, new Vector2(0f, 24f), new Vector2(356f, 92f));

            InputField roleNameInput = CreateInput(rightCard.transform, "RoleNameInput", "输入角色昵称...", new Vector2(-50f, -74f), new Vector2(246f, 44f));
            Button randomBtn = CreateButton(rightCard.transform, "RandomNameBtn", "随机", new Vector2(130f, -74f), new Vector2(94f, 44f), ColBlue, ColTextPrimary, out _);
            Button createBtn = CreateButton(rightCard.transform, "CreateRoleBtn", "创建角色并进入 3D 世界", new Vector2(0f, -172f), new Vector2(352f, 52f), ColEmerald, ColTextPrimary, out _);

            collector.SetEntry(UIRefKeyConst.RoleSectorTitleText, sectorTitle);
            collector.SetEntry(UIRefKeyConst.BackToLoginButton, backBtn);
            collector.SetEntry(UIRefKeyConst.RoleListContent, listContent.transform);
            collector.SetEntry(UIRefKeyConst.RoleItemTemplate, roleTemplate);
            collector.SetEntry(UIRefKeyConst.Prof1Button, p1);
            collector.SetEntry(UIRefKeyConst.Prof2Button, p2);
            collector.SetEntry(UIRefKeyConst.Prof3Button, p3);
            collector.SetEntry(UIRefKeyConst.Prof4Button, p4);
            collector.SetEntry(UIRefKeyConst.ProfDescText, profDesc);
            collector.SetEntry(UIRefKeyConst.RoleNameInput, roleNameInput);
            collector.SetEntry(UIRefKeyConst.RandomNameButton, randomBtn);
            collector.SetEntry(UIRefKeyConst.CreateRoleButton, createBtn);
            return root;
        }

        private static GameObject BuildWorldHudUI()
        {
            GameObject root = CreateWindowRoot(UIWindowConst.WorldHudUI, out UIReferenceCollector collector);

            // 1. 顶部主状态栏（角色信息 + 顶部独立快捷入口：邮件/活动/排行/GM + 地图/时间/选角/登出）
            GameObject topBar = CreatePanel(root.transform, "TopBar", new Vector2(1250f, 64f), new Color(0.06f, 0.09f, 0.15f, 0.86f));
            topBar.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 322f);

            // 左上角可点击头像信息框（点击弹出玩家资料与一键复制 ID）
            GameObject profileObj = CreatePanel(topBar.transform, "RoleProfileBtn", new Vector2(322f, 54f), new Color(0.11f, 0.16f, 0.25f, 0.90f));
            profileObj.GetComponent<RectTransform>().anchoredPosition = new Vector2(-444f, 0f);
            Button roleProfileBtn = profileObj.AddComponent<Button>();
            GameObject avatarBox = CreatePanel(profileObj.transform, "AvatarBox", new Vector2(40f, 40f), ColGold);
            avatarBox.GetComponent<RectTransform>().anchoredPosition = new Vector2(-134f, 0f);
            CreateText(avatarBox.transform, "AvatarText", "ID", 14, ColTextDark, Vector2.zero, new Vector2(36f, 36f), TextAnchor.MiddleCenter);
            Text roleInfo = CreateText(profileObj.transform, "RoleInfo", "角色加载中...", 14, ColTextPrimary, new Vector2(22f, 11f), new Vector2(262f, 22f), TextAnchor.MiddleLeft);
            Text currencyInfo = CreateText(profileObj.transform, "CurrencyInfo", "金币 0 | 钻石 0", 12, ColGold, new Vector2(22f, -13f), new Vector2(262f, 20f), TextAnchor.MiddleLeft);

            // 顶部独立系统图标：好友、邮箱、活动、排行榜、GM
            Button friendBtn = CreateButton(topBar.transform, "FriendBtn", "好友", new Vector2(-238f, 0f), new Vector2(62f, 34f), ColEmerald, ColTextPrimary, out _);
            Button mailBtn = CreateButton(topBar.transform, "MailBtn", "邮箱", new Vector2(-170f, 0f), new Vector2(62f, 34f), ColGhost, ColTextPrimary, out _);
            Button activityBtn = CreateButton(topBar.transform, "ActivityBtn", "活动", new Vector2(-102f, 0f), new Vector2(62f, 34f), ColGold, ColTextDark, out _);
            Button rankBtn = CreateButton(topBar.transform, "RankBtn", "排行", new Vector2(-34f, 0f), new Vector2(62f, 34f), ColGhost, ColTextPrimary, out _);
            Button gmBtn = CreateButton(topBar.transform, "GmBtn", "GM", new Vector2(30f, 0f), new Vector2(52f, 34f), new Color(0.32f, 0.24f, 0.44f, 0.92f), ColTextMuted, out _);

            Text mapInfo = CreateText(topBar.transform, "MapInfo", "[1服] 晨曦主城 · 1线", 14, ColTextPrimary, new Vector2(220f, 0f), new Vector2(265f, 32f));
            Text clockText = CreateText(topBar.transform, "Clock", "--:--:--", 13, ColTextMuted, new Vector2(400f, 0f), new Vector2(82f, 32f));
            Button returnRoleBtn = CreateButton(topBar.transform, "ReturnRoleBtn", "选角", new Vector2(490f, 0f), new Vector2(66f, 34f), ColGhost, ColTextPrimary, out _);
            Button logoutBtn = CreateButton(topBar.transform, "LogoutBtn", "登出", new Vector2(564f, 0f), new Vector2(66f, 34f), ColDanger, ColTextPrimary, out _);

            // 2. 右上角世界地图传送与场景工具面板
            GameObject mapBar = CreatePanel(root.transform, "MapTravelPanel", new Vector2(174f, 230f), new Color(0.06f, 0.09f, 0.15f, 0.80f));
            mapBar.GetComponent<RectTransform>().anchoredPosition = new Vector2(544f, 156f);
            CreateText(mapBar.transform, "MapTitle", "世界地图传送", 13, ColGold, new Vector2(0f, 95f), new Vector2(160f, 22f));
            Button map101Btn = CreateButton(mapBar.transform, "Map101Btn", "101 晨曦主城", new Vector2(0f, 58f), new Vector2(154f, 32f), ColGhost, ColTextPrimary, out _);
            Button map102Btn = CreateButton(mapBar.transform, "Map102Btn", "102 翡翠原野", new Vector2(0f, 20f), new Vector2(154f, 32f), ColEmerald, ColTextPrimary, out _);
            Button map103Btn = CreateButton(mapBar.transform, "Map103Btn", "103 暗影峡谷", new Vector2(0f, -18f), new Vector2(154f, 32f), ColBlue, ColTextPrimary, out _);
            Button crossBtn = CreateButton(mapBar.transform, "CrossBtn", "201 跨服龙脊荒原", new Vector2(0f, -56f), new Vector2(154f, 32f), ColPurple, ColTextPrimary, out _);
            Button sceneToolsBtn = CreateButton(mapBar.transform, "SceneToolsBtn", "分线 / PK / 观摩", new Vector2(0f, -94f), new Vector2(154f, 32f), ColGold, ColTextDark, out _);

            // 3. 左下角多频道聊天框（支持切换世界/本服/附近/队伍/公会频道）
            GameObject chatBox = CreatePanel(root.transform, "ChatBox", new Vector2(335f, 150f), new Color(0.05f, 0.08f, 0.13f, 0.80f));
            chatBox.GetComponent<RectTransform>().anchoredPosition = new Vector2(-460f, -268f);
            Text chatLog = CreateText(chatBox.transform, "ChatLog", "[系统] WASD/点击地面移动 · 右键转镜头 · Space翻滚", 12, ColTextMuted, new Vector2(0f, 18f), new Vector2(315f, 92f), TextAnchor.LowerLeft);
            Button chatChannelBtn = CreateButton(chatBox.transform, "ChatChannelBtn", "世界", new Vector2(-130f, -50f), new Vector2(56f, 32f), ColGhost, ColGold, out _);
            InputField chatInput = CreateInput(chatBox.transform, "ChatInput", "世界频道聊天...", new Vector2(-10f, -50f), new Vector2(174f, 32f));
            Button chatSendBtn = CreateButton(chatBox.transform, "ChatSendBtn", "发送", new Vector2(122f, -50f), new Vector2(68f, 32f), ColBlue, ColTextPrimary, out _);

            // 4. 底部中央 8 大独立核心系统功能栏（两排紧凑清晰：背包/养成/任务/副本 + 公会/组队/拍卖/商城）
            GameObject bottomMenu = CreatePanel(root.transform, "BottomMenu", new Vector2(510f, 92f), new Color(0.06f, 0.09f, 0.15f, 0.84f));
            bottomMenu.GetComponent<RectTransform>().anchoredPosition = new Vector2(-20f, -296f);
            Button bagBtn = CreateButton(bottomMenu.transform, "BagBtn", "背包", new Vector2(-186f, 22f), new Vector2(112f, 36f), ColGhost, ColTextPrimary, out _);
            Button growthBtn = CreateButton(bottomMenu.transform, "GrowthBtn", "养成", new Vector2(-62f, 22f), new Vector2(112f, 36f), ColGhost, ColTextPrimary, out _);
            Button questBtn = CreateButton(bottomMenu.transform, "QuestBtn", "任务", new Vector2(62f, 22f), new Vector2(112f, 36f), ColGhost, ColTextPrimary, out _);
            Button dungeonBtn = CreateButton(bottomMenu.transform, "DungeonBtn", "副本", new Vector2(186f, 22f), new Vector2(112f, 36f), ColBlue, ColTextPrimary, out _);

            Button guildBtn = CreateButton(bottomMenu.transform, "GuildBtn", "公会", new Vector2(-186f, -22f), new Vector2(112f, 36f), ColGhost, ColTextPrimary, out _);
            Button teamBtn = CreateButton(bottomMenu.transform, "TeamBtn", "组队", new Vector2(-62f, -22f), new Vector2(112f, 36f), ColGhost, ColTextPrimary, out _);
            Button auctionBtn = CreateButton(bottomMenu.transform, "AuctionBtn", "拍卖行", new Vector2(62f, -22f), new Vector2(112f, 36f), ColGhost, ColTextPrimary, out _);
            Button shopBtn = CreateButton(bottomMenu.transform, "ShopBtn", "商城", new Vector2(186f, -22f), new Vector2(112f, 36f), ColGold, ColTextDark, out _);

            // 5. 右下角动作战斗技能栏
            GameObject combatBar = CreatePanel(root.transform, "CombatBar", new Vector2(360f, 114f), new Color(0.06f, 0.09f, 0.15f, 0.84f));
            combatBar.GetComponent<RectTransform>().anchoredPosition = new Vector2(445f, -286f);
            Button s1 = CreateButton(combatBar.transform, "Skill1Btn", "技能1", new Vector2(-128f, 24f), new Vector2(78f, 40f), ColBlue, ColTextPrimary, out _);
            Button s2 = CreateButton(combatBar.transform, "Skill2Btn", "技能2", new Vector2(-43f, 24f), new Vector2(78f, 40f), ColBlue, ColTextPrimary, out _);
            Button s3 = CreateButton(combatBar.transform, "Skill3Btn", "技能3", new Vector2(43f, 24f), new Vector2(78f, 40f), ColPurple, ColTextPrimary, out _);
            Button s4 = CreateButton(combatBar.transform, "Skill4Btn", "大招4", new Vector2(128f, 24f), new Vector2(78f, 40f), ColGold, ColTextDark, out _);
            Button dodgeBtn = CreateButton(combatBar.transform, "DodgeBtn", "翻滚 (Space)", new Vector2(-86f, -26f), new Vector2(160f, 36f), ColGhost, ColTextPrimary, out _);
            Button autoBtn = CreateButton(combatBar.transform, "AutoFightBtn", "自动战斗: 关", new Vector2(86f, -26f), new Vector2(160f, 36f), ColEmerald, ColTextPrimary, out _);

            CreateCooldownOverlay(s1.transform, new Vector2(78f, 40f), out Image s1CdFill, out Text s1CdText);
            CreateCooldownOverlay(s2.transform, new Vector2(78f, 40f), out Image s2CdFill, out Text s2CdText);
            CreateCooldownOverlay(s3.transform, new Vector2(78f, 40f), out Image s3CdFill, out Text s3CdText);
            CreateCooldownOverlay(s4.transform, new Vector2(78f, 40f), out Image s4CdFill, out Text s4CdText);
            CreateCooldownOverlay(dodgeBtn.transform, new Vector2(160f, 36f), out Image dodgeCdFill, out Text dodgeCdText);

            collector.SetEntry(UIRefKeyConst.HudRoleProfileButton, roleProfileBtn);
            collector.SetEntry(UIRefKeyConst.HudRoleInfoText, roleInfo);
            collector.SetEntry(UIRefKeyConst.HudCurrencyText, currencyInfo);
            collector.SetEntry(UIRefKeyConst.HudMapInfoText, mapInfo);
            collector.SetEntry(UIRefKeyConst.HudClockText, clockText);
            collector.SetEntry(UIRefKeyConst.HudReturnRoleButton, returnRoleBtn);
            collector.SetEntry(UIRefKeyConst.HudLogoutButton, logoutBtn);
            collector.SetEntry(UIRefKeyConst.HudMap101Button, map101Btn);
            collector.SetEntry(UIRefKeyConst.HudMap102Button, map102Btn);
            collector.SetEntry(UIRefKeyConst.HudMap103Button, map103Btn);
            collector.SetEntry(UIRefKeyConst.HudCrossButton, crossBtn);
            collector.SetEntry(UIRefKeyConst.HudSceneToolsButton, sceneToolsBtn);
            collector.SetEntry(UIRefKeyConst.HudChatLogText, chatLog);
            collector.SetEntry(UIRefKeyConst.HudChatChannelButton, chatChannelBtn);
            collector.SetEntry(UIRefKeyConst.HudChatInput, chatInput);
            collector.SetEntry(UIRefKeyConst.HudChatSendButton, chatSendBtn);

            collector.SetEntry(UIRefKeyConst.HudBagButton, bagBtn);
            collector.SetEntry(UIRefKeyConst.HudGrowthButton, growthBtn);
            collector.SetEntry(UIRefKeyConst.HudQuestButton, questBtn);
            collector.SetEntry(UIRefKeyConst.HudDungeonButton, dungeonBtn);
            collector.SetEntry(UIRefKeyConst.HudGuildButton, guildBtn);
            collector.SetEntry(UIRefKeyConst.HudTeamButton, teamBtn);
            collector.SetEntry(UIRefKeyConst.HudAuctionButton, auctionBtn);
            collector.SetEntry(UIRefKeyConst.HudShopButton, shopBtn);
            collector.SetEntry(UIRefKeyConst.HudFriendButton, friendBtn);
            collector.SetEntry(UIRefKeyConst.HudMailButton, mailBtn);
            collector.SetEntry(UIRefKeyConst.HudActivityButton, activityBtn);
            collector.SetEntry(UIRefKeyConst.HudRankButton, rankBtn);
            collector.SetEntry(UIRefKeyConst.HudGmButton, gmBtn);

            collector.SetEntry(UIRefKeyConst.HudSkill1Button, s1);
            collector.SetEntry(UIRefKeyConst.HudSkill2Button, s2);
            collector.SetEntry(UIRefKeyConst.HudSkill3Button, s3);
            collector.SetEntry(UIRefKeyConst.HudSkill4Button, s4);
            collector.SetEntry(UIRefKeyConst.HudSkill1CdFill, s1CdFill);
            collector.SetEntry(UIRefKeyConst.HudSkill2CdFill, s2CdFill);
            collector.SetEntry(UIRefKeyConst.HudSkill3CdFill, s3CdFill);
            collector.SetEntry(UIRefKeyConst.HudSkill4CdFill, s4CdFill);
            collector.SetEntry(UIRefKeyConst.HudSkill1CdText, s1CdText);
            collector.SetEntry(UIRefKeyConst.HudSkill2CdText, s2CdText);
            collector.SetEntry(UIRefKeyConst.HudSkill3CdText, s3CdText);
            collector.SetEntry(UIRefKeyConst.HudSkill4CdText, s4CdText);
            collector.SetEntry(UIRefKeyConst.HudDodgeButton, dodgeBtn);
            collector.SetEntry(UIRefKeyConst.HudDodgeCdFill, dodgeCdFill);
            collector.SetEntry(UIRefKeyConst.HudDodgeCdText, dodgeCdText);
            collector.SetEntry(UIRefKeyConst.HudAutoFightButton, autoBtn);
            return root;
        }

        private static GameObject BuildTabbedModalUI(string windowName, string title)
        {
            GameObject root = CreateWindowRoot(windowName, out UIReferenceCollector collector);
            CreateFullBackdrop(root.transform, new Color(0f, 0f, 0f, 0.62f));

            GameObject panel = CreatePanel(root.transform, "Panel", new Vector2(860f, 590f), ColPanel);
            Text titleText = CreateText(panel.transform, "TitleText", title, 22, ColGold, new Vector2(-60f, 256f), new Vector2(640f, 38f), TextAnchor.MiddleLeft);
            Text subText = CreateText(panel.transform, "SubtitleText", string.Empty, 13, ColTextMuted, new Vector2(0f, 220f), new Vector2(790f, 24f), TextAnchor.MiddleLeft);
            Button closeBtn = CreateButton(panel.transform, "CloseButton", "关闭", new Vector2(356f, 256f), new Vector2(92f, 36f), ColDanger, ColTextPrimary, out _);

            // 页签栏
            GameObject tabBar = new GameObject("TabBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            tabBar.transform.SetParent(panel.transform, false);
            RectTransform tabRect = tabBar.GetComponent<RectTransform>();
            tabRect.anchoredPosition = new Vector2(0f, 180f);
            tabRect.sizeDelta = new Vector2(796f, 38f);
            HorizontalLayoutGroup tabLayout = tabBar.GetComponent<HorizontalLayoutGroup>();
            tabLayout.spacing = 8f;
            tabLayout.childControlHeight = false;
            tabLayout.childControlWidth = false;
            tabLayout.childForceExpandHeight = false;
            tabLayout.childForceExpandWidth = false;

            // 顶部功能操作栏（输入框、创建、一键领取等）
            GameObject actionBar = new GameObject("ActionBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            actionBar.transform.SetParent(panel.transform, false);
            RectTransform actRect = actionBar.GetComponent<RectTransform>();
            actRect.anchoredPosition = new Vector2(0f, 136f);
            actRect.sizeDelta = new Vector2(796f, 38f);
            HorizontalLayoutGroup actLayout = actionBar.GetComponent<HorizontalLayoutGroup>();
            actLayout.spacing = 10f;
            actLayout.childControlHeight = false;
            actLayout.childControlWidth = false;
            actLayout.childForceExpandHeight = false;
            actLayout.childForceExpandWidth = false;

            // 可滚动列表区域
            GameObject scrollObj = new GameObject("ScrollView", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
            scrollObj.transform.SetParent(panel.transform, false);
            RectTransform scrollRectTf = scrollObj.GetComponent<RectTransform>();
            scrollRectTf.anchoredPosition = new Vector2(0f, -86f);
            scrollRectTf.sizeDelta = new Vector2(800f, 385f);
            scrollObj.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.10f, 0.65f);
            scrollObj.GetComponent<Mask>().showMaskGraphic = true;

            GameObject listContainer = new GameObject("ListContent", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            listContainer.transform.SetParent(scrollObj.transform, false);
            RectTransform contentRect = listContainer.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0.5f, 1f);
            contentRect.anchorMax = new Vector2(0.5f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = new Vector2(0f, -6f);
            contentRect.sizeDelta = new Vector2(784f, 380f);

            VerticalLayoutGroup vlg = listContainer.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.padding = new RectOffset(4, 4, 4, 12);
            vlg.childControlHeight = false;
            vlg.childControlWidth = false;
            vlg.childForceExpandHeight = false;
            vlg.childForceExpandWidth = false;

            ContentSizeFitter csf = listContainer.GetComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scrollRect = scrollObj.GetComponent<ScrollRect>();
            scrollRect.content = contentRect;
            scrollRect.viewport = scrollRectTf;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.scrollSensitivity = 28f;

            collector.SetEntry(UIRefKeyConst.TitleText, titleText);
            collector.SetEntry(UIRefKeyConst.SubtitleText, subText);
            collector.SetEntry(UIRefKeyConst.CloseButton, closeBtn);
            collector.SetEntry(UIRefKeyConst.TabBar, tabBar.transform);
            collector.SetEntry(UIRefKeyConst.ActionBar, actionBar.transform);
            collector.SetEntry(UIRefKeyConst.ListContent, listContainer.transform);
            return root;
        }

        private static GameObject CreateWindowRoot(string name, out UIReferenceCollector collector)
        {
            GameObject root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            collector = root.AddComponent<UIReferenceCollector>();
            return root;
        }

        private static void CreateFullBackdrop(Transform parent, Color color)
        {
            GameObject obj = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            obj.GetComponent<Image>().color = color;
        }

        private static GameObject CreatePanel(Transform parent, string name, Vector2 size, Color color)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<RectTransform>().sizeDelta = size;
            Image img = obj.GetComponent<Image>();
            img.color = color;
            if (RoundedRect != null)
            {
                img.sprite = RoundedRect;
                img.type = Image.Type.Sliced;
            }
            Outline outline = obj.AddComponent<Outline>();
            outline.effectColor = ColGoldBorder;
            outline.effectDistance = new Vector2(1.2f, -1.2f);
            return obj;
        }

        private static Text CreateText(
            Transform parent,
            string name,
            string content,
            int fontSize,
            Color color,
            Vector2 pos,
            Vector2 size,
            TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            Text text = obj.GetComponent<Text>();
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static InputField CreateInput(Transform parent, string name, string placeholderText, Vector2 pos, Vector2 size)
        {
            GameObject obj = CreatePanel(parent, name, size, ColInput);
            obj.GetComponent<RectTransform>().anchoredPosition = pos;
            InputField input = obj.AddComponent<InputField>();
            Text textComp = CreateText(obj.transform, "Text", string.Empty, 14, ColTextPrimary, Vector2.zero, size - new Vector2(18f, 8f), TextAnchor.MiddleLeft);
            Text placeholder = CreateText(obj.transform, "Placeholder", placeholderText, 14, ColTextMuted, Vector2.zero, size - new Vector2(18f, 8f), TextAnchor.MiddleLeft);
            input.textComponent = textComp;
            input.placeholder = placeholder;
            return input;
        }

        private static Button CreateButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color bgColor, Color textColor, out Text labelText)
        {
            GameObject obj = CreatePanel(parent, name, size, bgColor);
            obj.GetComponent<RectTransform>().anchoredPosition = pos;
            Image img = obj.GetComponent<Image>();
            if (RoundedPill != null && size.y <= 46f)
            {
                img.sprite = RoundedPill;
                img.type = Image.Type.Sliced;
            }
            Shadow shadow = obj.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
            shadow.effectDistance = new Vector2(0f, -2f);
            Button button = obj.AddComponent<Button>();
            labelText = CreateText(obj.transform, "Text", label, 14, textColor, Vector2.zero, size - new Vector2(8f, 4f));
            return button;
        }

        private static GameObject BuildWaitingUI()
        {
            GameObject root = CreateWindowRoot(UIWindowConst.WaitingUI, out UIReferenceCollector collector);
            GameObject blocker = new GameObject("Blocker", typeof(RectTransform), typeof(Image));
            blocker.transform.SetParent(root.transform, false);
            RectTransform blockerRect = blocker.GetComponent<RectTransform>();
            blockerRect.anchorMin = Vector2.zero;
            blockerRect.anchorMax = Vector2.one;
            blockerRect.offsetMin = Vector2.zero;
            blockerRect.offsetMax = Vector2.zero;
            blocker.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.08f, 0.56f);

            GameObject card = CreatePanel(root.transform, "WaitingCard", new Vector2(320f, 84f), ColCardBg);
            Text tipText = CreateText(card.transform, "TipText", "请稍候...", 16, ColGold, Vector2.zero, new Vector2(290f, 52f));
            collector.SetEntry(UIRefKeyConst.Waiting.TipText, tipText);
            return root;
        }

        private static void CreateCooldownOverlay(Transform buttonTransform, Vector2 size, out Image fillImage, out Text countdownText)
        {
            GameObject fillObj = new GameObject("CdFill", typeof(RectTransform), typeof(Image));
            fillObj.transform.SetParent(buttonTransform, false);
            RectTransform fillRect = fillObj.GetComponent<RectTransform>();
            fillRect.anchoredPosition = Vector2.zero;
            fillRect.sizeDelta = size;

            fillImage = fillObj.GetComponent<Image>();
            if (RoundedPill != null)
            {
                fillImage.sprite = RoundedPill;
            }
            fillImage.type = Image.Type.Filled;
            fillImage.fillMethod = Image.FillMethod.Horizontal;
            fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImage.fillAmount = 0f;
            fillImage.color = new Color(0.03f, 0.05f, 0.10f, 0.78f);
            fillImage.raycastTarget = false;
            fillImage.enabled = false;

            countdownText = CreateText(buttonTransform, "CdText", string.Empty, 15, ColGold, Vector2.zero, size);
            countdownText.raycastTarget = false;
            countdownText.fontStyle = FontStyle.Bold;
        }
    }
}
