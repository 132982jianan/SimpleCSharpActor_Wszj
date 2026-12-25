using Common;
using Common.Context;
using Common.Di;
using Common.Nacos;
using Common.Proto;
using Common.Rpc;
using Common.Time;
using Game.ClientMessage;
using Game.Modules.Account;
using Game.Modules.Account.Handler;
using Game.Modules.Account.Manager;
using Game.Modules.Activity;
using Game.Modules.Activity.Handler;
using Game.Modules.Activity.Manager;
using Game.Modules.ActorHandler;
using Game.Modules.Auction;
using Game.Modules.Auction.Handler;
using Game.Modules.Auction.Manager;
using Game.Modules.BagEquip;
using Game.Modules.BagEquip.Handler;
using Game.Modules.BagEquip.Manager;
using Game.Modules.Chat;
using Game.Modules.Chat.Handler;
using Game.Modules.Chat.Manager;
using Game.Modules.DungeonPvp;
using Game.Modules.DungeonPvp.Handler;
using Game.Modules.DungeonPvp.Manager;
using Game.Modules.Friend;
using Game.Modules.Friend.Handler;
using Game.Modules.Friend.Manager;
using Game.Modules.Gm;
using Game.Modules.Gm.Handler;
using Game.Modules.Gm.Manager;
using Game.Modules.Growth;
using Game.Modules.Growth.Handler;
using Game.Modules.Growth.Manager;
using Game.Modules.Guild;
using Game.Modules.Guild.Handler;
using Game.Modules.Guild.Manager;
using Game.Modules.Mail;
using Game.Modules.Mail.Handler;
using Game.Modules.Mail.Manager;
using Game.Modules.Map;
using Game.Modules.Map.Handler;
using Game.Modules.Map.Manager;
using Game.Modules.Player;
using Game.Modules.Player.Handler;
using Game.Modules.Player.Manager;
using Game.Modules.Quest;
using Game.Modules.Quest.Handler;
using Game.Modules.Quest.Manager;
using Game.Modules.Rank;
using Game.Modules.Rank.Handler;
using Game.Modules.Rank.Manager;
using Game.Modules.Session;
using Game.Modules.Session.Handler;
using Game.Modules.Session.Manager;
using Game.Modules.Shop;
using Game.Modules.Shop.Handler;
using Game.Modules.Shop.Manager;
using Game.Modules.SkillTalent;
using Game.Modules.SkillTalent.Handler;
using Game.Modules.SkillTalent.Manager;
using Game.Modules.Team;
using Game.Modules.Team.Handler;
using Game.Modules.Team.Manager;
using Game.Modules.Transfer;
using Game.Modules.Transfer.Manager;
using Game.Net;
using Game.Rpc;
using Google.Protobuf;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Proto;

namespace Game;

/// <summary>Game 同构逻辑与场景服唯一启动与优雅停机入口（支持 --serverType=normal|cross）</summary>
public static class GameStart
{
    public static void RegisterBeans(DiContainer diContainer)
    {
        var playerRequestRegistry = new PlayerRequestRegistry();

        ////////// 1. 协议注册表与核心会话/账号/切服/玩家/3D 地图领域 //////////
        diContainer.ProvideService(playerRequestRegistry);
        diContainer.Provide(new TransferManager());
        diContainer.ProvideService(new TransferService());
        diContainer.Provide(new SessionManager());
        diContainer.ProvideService(new SessionService());
        diContainer.Provide(new AccountProtoManager());
        diContainer.Provide(new AccountManager());
        diContainer.ProvideService(new AccountService());
        diContainer.Provide(new PlayerAttrManager());
        diContainer.Provide(new PlayerProtoManager());
        diContainer.Provide(new PlayerManager());
        diContainer.ProvideService(new PlayerService());
        diContainer.Provide(new MapManager());
        diContainer.ProvideService(new MapService());

        ////////// 2. MMO 5 大业务域服务与管理器 //////////
        diContainer.Provide(new SkillTalentManager());
        diContainer.ProvideService(new SkillTalentService());
        diContainer.Provide(new BagEquipManager());
        diContainer.ProvideService(new BagEquipService());
        diContainer.Provide(new GrowthManager());
        diContainer.ProvideService(new GrowthService());
        diContainer.Provide(new QuestManager());
        diContainer.ProvideService(new QuestService());
        diContainer.Provide(new DungeonPvpManager());
        diContainer.ProvideService(new DungeonPvpService());
        diContainer.Provide(new GuildClientManager());
        diContainer.ProvideService(new GuildClientService());
        diContainer.Provide(new TeamClientManager());
        diContainer.ProvideService(new TeamClientService());
        diContainer.Provide(new FriendClientManager());
        diContainer.ProvideService(new FriendClientService());
        diContainer.Provide(new ChatManager());
        diContainer.ProvideService(new ChatService());
        diContainer.Provide(new AuctionClientManager());
        diContainer.ProvideService(new AuctionClientService());
        diContainer.Provide(new ShopProtoManager());
        diContainer.Provide(new ShopManager());
        diContainer.ProvideService(new ShopService());
        diContainer.Provide(new MailClientManager());
        diContainer.ProvideService(new MailClientService());
        diContainer.Provide(new ActivityManager());
        diContainer.ProvideService(new ActivityService());
        diContainer.Provide(new RankManager());
        diContainer.ProvideService(new RankService());
        diContainer.Provide(new GmManager());
        diContainer.ProvideService(new GmService());

        ////////// 3. 四大 ActorHandler 与 Game gRPC 实现 //////////
        diContainer.ProvideActorHandler(new SessionActorHandler());
        diContainer.ProvideActorHandler(new AccountActorHandler());
        diContainer.ProvideActorHandler(new PlayerActorHandler());
        diContainer.ProvideActorHandler(new MapActorHandler());
        diContainer.Provide(new GameRpcImpl());

        // 绑定全部客户端上行协议处理器（启动期强校验全部奇数 MsgId 零重复、零遗漏）
        RegisterClientHandlers(diContainer, playerRequestRegistry);
    }

    private static void RegisterClientHandlers(DiContainer diContainer, PlayerRequestRegistry playerRequestRegistry)
    {
        ////////// Session 阶段（3）//////////
        playerRequestRegistry.BindSession(diContainer, new HeartBeatHandler());     // 心跳与逻辑时钟校时
        playerRequestRegistry.BindSession(diContainer, new AccountLoginHandler());  // 账号原子占位登录
        playerRequestRegistry.BindSession(diContainer, new TransferLoginHandler()); // 跨服直连免选角令牌登录

        ////////// Account 阶段（5）//////////
        playerRequestRegistry.BindAccount(diContainer, new RoleListHandler());       // 当前区服角色列表查询
        playerRequestRegistry.BindAccount(diContainer, new RoleCreateHandler());     // 创建 4 职业角色
        playerRequestRegistry.BindAccount(diContainer, new RoleDeleteHandler());     // 删除角色
        playerRequestRegistry.BindAccount(diContainer, new RoleRandomNameHandler()); // 随机角色昵称
        playerRequestRegistry.BindAccount(diContainer, new PlayerLoginHandler());    // 选角进入游戏

        ////////// Player 阶段 - 基础与地图战斗（13）//////////
        playerRequestRegistry.BindPlayer(diContainer, new ReturnToSelectRoleHandler()); // 退回选角界面
        playerRequestRegistry.BindPlayer(diContainer, new MapEnterHandler());           // 进图获取首帧 AOI 快照
        playerRequestRegistry.BindPlayer(diContainer, new MapMoveHandler());            // 3D 移动同步
        playerRequestRegistry.BindPlayer(diContainer, new MapChangeMapHandler());       // 传送阵/跨服直连切图
        playerRequestRegistry.BindPlayer(diContainer, new MapLineListHandler());        // 查询分线列表
        playerRequestRegistry.BindPlayer(diContainer, new MapSwitchLineHandler());      // 切换分线
        playerRequestRegistry.BindPlayer(diContainer, new MapPickItemHandler());        // 拾取地面掉落
        playerRequestRegistry.BindPlayer(diContainer, new MapRespawnHandler());         // 死亡复活
        playerRequestRegistry.BindPlayer(diContainer, new MapSetPkModeHandler());       // 切换 PK 模式
        playerRequestRegistry.BindPlayer(diContainer, new MapInspectPlayerHandler());   // 查看场景玩家详情
        playerRequestRegistry.BindPlayer(diContainer, new MapUseSkillHandler());        // 释放技能与连招
        playerRequestRegistry.BindPlayer(diContainer, new MapDodgeRollHandler());       // 动作翻滚闪避（无敌帧）
        playerRequestRegistry.BindPlayer(diContainer, new MapInterruptSkillHandler());  // 取消前摇或引导施法

        ////////// Player 阶段 - 技能天赋、背包与装备（14）//////////
        playerRequestRegistry.BindPlayer(diContainer, new SkillUpgradeHandler());       // 技能升级
        playerRequestRegistry.BindPlayer(diContainer, new SkillEquipSlotHandler());     // 技能快捷栏装配
        playerRequestRegistry.BindPlayer(diContainer, new SkillTogglePassiveHandler()); // 被动或光环开关
        playerRequestRegistry.BindPlayer(diContainer, new TalentAllocateHandler());     // 职业天赋加点
        playerRequestRegistry.BindPlayer(diContainer, new TalentResetHandler());        // 职业天赋洗点
        playerRequestRegistry.BindPlayer(diContainer, new BagSortHandler());            // 背包整理
        playerRequestRegistry.BindPlayer(diContainer, new BagUseItemHandler());         // 使用消耗品
        playerRequestRegistry.BindPlayer(diContainer, new BagDropItemHandler());        // 丢弃道具至地面
        playerRequestRegistry.BindPlayer(diContainer, new BagDeleteItemHandler());      // 销毁背包道具
        playerRequestRegistry.BindPlayer(diContainer, new EquipWearHandler());          // 穿脱装备
        playerRequestRegistry.BindPlayer(diContainer, new EquipEnhanceHandler());       // 部位强化
        playerRequestRegistry.BindPlayer(diContainer, new EquipRefineHandler());        // 装备精炼
        playerRequestRegistry.BindPlayer(diContainer, new EquipGemInlayHandler());      // 宝石镶嵌拆卸
        playerRequestRegistry.BindPlayer(diContainer, new EquipDecomposeHandler());     // 装备分解回收

        ////////// Player 阶段 - 养成、任务与副本玩法（16）//////////
        playerRequestRegistry.BindPlayer(diContainer, new PetActionHandler());          // 宠物出战升级升星
        playerRequestRegistry.BindPlayer(diContainer, new MountActionHandler());        // 坐骑骑乘进阶幻化
        playerRequestRegistry.BindPlayer(diContainer, new WingUpgradeHandler());        // 翅膀进阶
        playerRequestRegistry.BindPlayer(diContainer, new ArtifactActionHandler());     // 神器解锁升阶佩戴
        playerRequestRegistry.BindPlayer(diContainer, new FashionEquipHandler());       // 时装穿戴解锁
        playerRequestRegistry.BindPlayer(diContainer, new TitleEquipHandler());         // 称号佩戴隐藏
        playerRequestRegistry.BindPlayer(diContainer, new AchievementClaimHandler());   // 成就领奖
        playerRequestRegistry.BindPlayer(diContainer, new QuestAcceptHandler());        // 接取任务
        playerRequestRegistry.BindPlayer(diContainer, new QuestTalkNpcHandler());       // NPC 对话推进任务
        playerRequestRegistry.BindPlayer(diContainer, new QuestClaimHandler());         // 领取任务奖励
        playerRequestRegistry.BindPlayer(diContainer, new DungeonEnterHandler());       // 进入单人副本
        playerRequestRegistry.BindPlayer(diContainer, new DungeonLeaveHandler());       // 离开副本回城
        playerRequestRegistry.BindPlayer(diContainer, new TowerActionHandler());        // 无尽爬塔挑战与扫荡
        playerRequestRegistry.BindPlayer(diContainer, new MatchStartHandler());         // 跨服副本与竞技场匹配
        playerRequestRegistry.BindPlayer(diContainer, new MatchCancelHandler());        // 取消跨服匹配
        playerRequestRegistry.BindPlayer(diContainer, new WorldBossListHandler());      // 世界 Boss 列表查询

        ////////// Player 阶段 - 公会、组队、社交、拍卖、商城、邮件、活动、排行与 GM（29）//////////
        playerRequestRegistry.BindPlayer(diContainer, new GuildListHandler());          // 公会列表查询
        playerRequestRegistry.BindPlayer(diContainer, new GuildCreateHandler());        // 创建公会
        playerRequestRegistry.BindPlayer(diContainer, new GuildJoinHandler());          // 加入公会
        playerRequestRegistry.BindPlayer(diContainer, new GuildLeaveHandler());         // 退出或解散公会
        playerRequestRegistry.BindPlayer(diContainer, new GuildManageHandler());        // 公会管理
        playerRequestRegistry.BindPlayer(diContainer, new GuildDonateHandler());        // 公会捐献
        playerRequestRegistry.BindPlayer(diContainer, new GuildTechUpgradeHandler());   // 公会科技升级
        playerRequestRegistry.BindPlayer(diContainer, new TeamListHandler());           // 队伍大厅
        playerRequestRegistry.BindPlayer(diContainer, new TeamCreateHandler());         // 创建跨服队伍
        playerRequestRegistry.BindPlayer(diContainer, new TeamJoinHandler());           // 加入跨服队伍
        playerRequestRegistry.BindPlayer(diContainer, new TeamLeaveHandler());          // 离开队伍
        playerRequestRegistry.BindPlayer(diContainer, new TeamManageHandler());         // 队伍管理与邀请
        playerRequestRegistry.BindPlayer(diContainer, new FriendListHandler());         // 好友黑名单列表
        playerRequestRegistry.BindPlayer(diContainer, new FriendActionHandler());       // 好友操作与赠礼
        playerRequestRegistry.BindPlayer(diContainer, new ChatSendHandler());           // 多频道聊天发送
        playerRequestRegistry.BindPlayer(diContainer, new ChatHistoryHandler());        // 频道聊天历史
        playerRequestRegistry.BindPlayer(diContainer, new AuctionListHandler());        // 拍卖行列表
        playerRequestRegistry.BindPlayer(diContainer, new AuctionSellHandler());        // 拍卖行上架
        playerRequestRegistry.BindPlayer(diContainer, new AuctionBidOrBuyHandler());    // 拍卖行竞拍或一口价
        playerRequestRegistry.BindPlayer(diContainer, new AuctionCancelHandler());      // 拍卖行下架
        playerRequestRegistry.BindPlayer(diContainer, new ShopListHandler());           // 商城列表
        playerRequestRegistry.BindPlayer(diContainer, new ShopBuyHandler());            // 商城购买
        playerRequestRegistry.BindPlayer(diContainer, new MailListHandler());           // 邮件列表
        playerRequestRegistry.BindPlayer(diContainer, new MailClaimHandler());          // 领取邮件附件
        playerRequestRegistry.BindPlayer(diContainer, new MailDeleteHandler());         // 删除邮件
        playerRequestRegistry.BindPlayer(diContainer, new ActivityClaimHandler());      // 签到/七日/活跃/战令领奖
        playerRequestRegistry.BindPlayer(diContainer, new RankListHandler());           // 多维排行榜查询
        playerRequestRegistry.BindPlayer(diContainer, new GmListHandler());             // 分类 GM 指令清单
        playerRequestRegistry.BindPlayer(diContainer, new GmCommandHandler());          // 执行 GM 调试指令
    }

    public static async Task RunAsync(NodeId nodeId, GameServerType serverType, CancellationToken shutdownToken)
    {
        await CommonStart.BootCommonAsync(NodeKind.Game, nodeId, RegisterBeans, initDbAndRedis: true, serverType: serverType);

        var daemonRpcImpl = DiContainer.Global.MustGet<DaemonRpcImpl>();
        var playerService = DiContainer.Global.MustGet<PlayerService>();
        var mapService = DiContainer.Global.MustGet<MapService>();
        daemonRpcImpl.NodeMetricsProvider = () => (playerService.OnlinePlayerCount, mapService.ActiveMapCount);
        daemonRpcImpl.MarqueeHandler = (content, priority) =>
        {
            var push = new SystemMarqueePush
            {
                Content = content,
                Priority = priority,
                SendTime = GameClock.Global.NowMillis
            };
            var delivered = playerService.BroadcastRawToOnline(0, (int)ClientMessageRegistry.ResolveMsgId(push), push.ToByteArray());
            return Task.FromResult(delivered);
        };

        var rpcServer = new RpcServer();
        var gameWsServer = new GameWsServer();
        try
        {
            var gameRpcImpl = DiContainer.Global.MustGet<GameRpcImpl>();
            await rpcServer.StartAsync(
                serviceCollection => serviceCollection.AddSingleton(gameRpcImpl),
                endpointRouteBuilder => endpointRouteBuilder.MapGrpcService<GameRpcImpl>());

            await gameWsServer.StartAsync();

            rpcServer.MarkReady();
            await NacosClient.Global.RegisterCurrentNodeAsync();
            CommonStart.MarkNodeStartedAndStartStats(shutdownToken);

            try { await Task.Delay(Timeout.Infinite, shutdownToken); }
            catch (OperationCanceledException) { }
        }
        finally
        {
            var sessionService = DiContainer.Global.MustGet<SessionService>();
            await CommonStart.ShutdownCommonAsync(rpcServer, async () =>
            {
                await gameWsServer.StopAsync();
                await sessionService.ShutdownAllSessionsAsync("服务器正在停服维护，请稍后重新登录");
                await gameWsServer.DisposeAsync();
            });
        }
    }
}
