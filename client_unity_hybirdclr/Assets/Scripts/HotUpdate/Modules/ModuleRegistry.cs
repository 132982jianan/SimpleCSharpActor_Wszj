using System;
using SimpleRustActor.HotUpdate.AutoFight;
using SimpleRustActor.HotUpdate.CombatFx;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.Auction;
using SimpleRustActor.HotUpdate.Modules.BagEquip;
using SimpleRustActor.HotUpdate.Modules.Chat;
using SimpleRustActor.HotUpdate.Modules.Clock;
using SimpleRustActor.HotUpdate.Modules.DungeonPvp;
using SimpleRustActor.HotUpdate.Modules.Friend;
using SimpleRustActor.HotUpdate.Modules.Gm;
using SimpleRustActor.HotUpdate.Modules.Growth;
using SimpleRustActor.HotUpdate.Modules.Guild;
using SimpleRustActor.HotUpdate.Modules.Login;
using SimpleRustActor.HotUpdate.Modules.MailActivity;
using SimpleRustActor.HotUpdate.Modules.MmoSystems;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Modules.Quest;
using SimpleRustActor.HotUpdate.Modules.Rank;
using SimpleRustActor.HotUpdate.Modules.Shop;
using SimpleRustActor.HotUpdate.Modules.Team;
using SimpleRustActor.HotUpdate.Modules.World;
using SimpleRustActor.HotUpdate.Scene3D;

namespace SimpleRustActor.HotUpdate.Modules
{
    /*
     功能：MMO 全部 15 个独立业务窗口与系统控制器统一注册表。
     */
    public static class ModuleRegistry
    {
        private static readonly Action[] WindowRegistrations =
        {
            () => UIManager.Register<LoginUI>(UIWindowConst.LoginUI),
            () => UIManager.Register<RoleSelectUI>(UIWindowConst.RoleSelectUI),
            () => UIManager.Register<WorldHudUI>(UIWindowConst.WorldHudUI),
            () => UIManager.Register<BagEquipModalUI>(UIWindowConst.BagEquipModalUI),
            () => UIManager.Register<GrowthModalUI>(UIWindowConst.GrowthModalUI),
            () => UIManager.Register<QuestModalUI>(UIWindowConst.QuestModalUI),
            () => UIManager.Register<DungeonPvpModalUI>(UIWindowConst.DungeonPvpModalUI),
            () => UIManager.Register<GuildModalUI>(UIWindowConst.GuildModalUI),
            () => UIManager.Register<TeamModalUI>(UIWindowConst.TeamModalUI),
            () => UIManager.Register<FriendModalUI>(UIWindowConst.FriendModalUI),
            () => UIManager.Register<AuctionModalUI>(UIWindowConst.AuctionModalUI),
            () => UIManager.Register<ShopModalUI>(UIWindowConst.ShopModalUI),
            () => UIManager.Register<MailModalUI>(UIWindowConst.MailModalUI),
            () => UIManager.Register<ActivityModalUI>(UIWindowConst.ActivityModalUI),
            () => UIManager.Register<RankModalUI>(UIWindowConst.RankModalUI),
            () => UIManager.Register<GmModalUI>(UIWindowConst.GmModalUI),
            () => UIManager.Register<SceneToolsModalUI>(UIWindowConst.SceneToolsModalUI),
        };

        public static int RegisteredWindowCount
        {
            get { return WindowRegistrations.Length; }
        }

        public static void InitAll()
        {
            for (int index = 0; index < WindowRegistrations.Length; index++)
            {
                WindowRegistrations[index]();
            }

            ClockCtrl.Init();
            PlayerCtrl.Init();
            LoginCtrl.Init();
            WorldCtrl.Init();
            ChatCtrl.Init();
            ShopCtrl.Init();
            RankCtrl.Init();
            MmoSystemsCtrl.Init();
        }

        public static void TickAll(float deltaTime)
        {
            ClockCtrl.Tick(deltaTime);
            MmoSceneManager.Tick(deltaTime);
            AutoFightController.Tick(deltaTime);
            CombatFxManager.Tick(deltaTime);
        }

        public static void StartEntry()
        {
            LoginCtrl.SwitchScreen(ScreenConst.Login);
        }
    }
}
