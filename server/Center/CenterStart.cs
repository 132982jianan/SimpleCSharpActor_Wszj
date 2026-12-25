using Center.Modules.ActorHandler;
using Center.Modules.Auction;
using Center.Modules.Auction.Manager;
using Center.Modules.Chat;
using Center.Modules.Chat.Manager;
using Center.Modules.CrossMapRoute;
using Center.Modules.CrossMapRoute.Manager;
using Center.Modules.Friend;
using Center.Modules.Friend.Manager;
using Center.Modules.FriendMgr;
using Center.Modules.FriendMgr.Manager;
using Center.Modules.Guild;
using Center.Modules.Guild.Manager;
using Center.Modules.GuildMgr;
using Center.Modules.GuildMgr.Manager;
using Center.Modules.Mail;
using Center.Modules.Mail.Manager;
using Center.Modules.Match;
using Center.Modules.Match.Manager;
using Center.Modules.Cache.CenterPlayerInfo;
using Center.Modules.Cache.CenterPlayerInfo.Manager;
using Center.Modules.Team;
using Center.Modules.Team.Manager;
using Center.Modules.WorldBoss;
using Center.Modules.WorldBoss.Manager;
using Center.Rpc;
using Common;
using Common.Context;
using Common.Di;
using Common.Nacos;
using Common.Rpc;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Center;

/// <summary>Center 全局有状态中枢唯一启动与优雅停机入口</summary>
public static class CenterStart
{
    public static void RegisterBeans(DiContainer diContainer)
    {
        diContainer.Provide(new CenterPlayerInfoManager());            // 全服玩家路由与摘要统一并发缓存管理器
        diContainer.ProvideService(new CenterPlayerInfoService());     // 全服玩家路由与摘要领域服务
        diContainer.Provide(new CrossMapRouteManager());              // 跨服公共图分线与动态副本调度管理器
        diContainer.ProvideService(new CrossMapRouteService());       // 跨服地图分线路由领域服务
        diContainer.Provide(new GuildProtoManager());                 // 公会 Protobuf 协议组装管理器
        diContainer.Provide(new GuildManager());                      // 单公会内部操作与独占落库管理器
        diContainer.ProvideService(new GuildService());               // 单公会领域服务
        diContainer.Provide(new GuildMgrManager());                   // 按区服分片的公会管理中枢管理器
        diContainer.ProvideService(new GuildMgrService());            // 公会管理中枢领域服务
        diContainer.Provide(new AuctionProtoManager());               // 拍卖行 Protobuf 协议组装管理器
        diContainer.Provide(new AuctionManager());                    // 分区拍卖行串行撮合与清算管理器
        diContainer.ProvideService(new AuctionService());             // 拍卖行领域服务
        diContainer.Provide(new TeamManager());                       // 跨服组队生命周期管理器
        diContainer.ProvideService(new TeamService());                // 跨服组队领域服务
        diContainer.Provide(new MatchManager());                      // 跨服副本与竞技场匹配管理器
        diContainer.ProvideService(new MatchService());               // 跨服匹配领域服务
        diContainer.Provide(new FriendProtoManager());                // 好友 Protobuf 协议组装管理器
        diContainer.Provide(new FriendManager());                     // 单角色好友高并发读写管理器
        diContainer.ProvideService(new FriendService());              // 单角色好友领域服务
        diContainer.Provide(new FriendMgrManager());                  // 按区服分片的好友管理中枢管理器
        diContainer.ProvideService(new FriendMgrService());           // 好友管理中枢领域服务
        diContainer.Provide(new ChatManager());                       // 多频道聊天内存历史缓存与路由管理器
        diContainer.ProvideService(new ChatService());                // 聊天领域服务
        diContainer.Provide(new WorldBossManager());                  // 世界 Boss 排期与公告管理器
        diContainer.ProvideService(new WorldBossService());           // 世界 Boss 领域服务
        diContainer.Provide(new MailProtoManager());                  // 邮件 Protobuf 协议组装管理器
        diContainer.Provide(new MailManager());                       // 按 RoleId 分片的邮件内存缓存与异步批量刷盘管理器
        diContainer.ProvideService(new MailService());                // 邮件领域服务

        diContainer.ProvideActorHandler(new GuildMgrActorHandler());        // GuildMgrActor 绑定器
        diContainer.ProvideActorHandler(new GuildActorHandler());           // GuildActor 绑定器
        diContainer.ProvideActorHandler(new AuctionActorHandler());         // AuctionActor 绑定器
        diContainer.ProvideActorHandler(new TeamMgrActorHandler());         // TeamMgrActor 绑定器
        diContainer.ProvideActorHandler(new MatchActorHandler());           // MatchActor 绑定器
        diContainer.ProvideActorHandler(new FriendMgrActorHandler());       // FriendMgrActor 绑定器
        diContainer.ProvideActorHandler(new FriendActorHandler());          // FriendActor 绑定器
        diContainer.ProvideActorHandler(new ChatActorHandler());            // ChatActor 绑定器
        diContainer.ProvideActorHandler(new WorldBossActorHandler());       // WorldBossActor 绑定器
        diContainer.ProvideActorHandler(new MailActorHandler());            // MailActor 绑定器
        diContainer.Provide(new CenterRpcImpl());                           // Center 节点 gRPC 服务实现
    }

    public static async Task RunAsync(NodeId nodeId, CancellationToken shutdownToken)
    {
        await CommonStart.BootCommonAsync(NodeKind.Center, nodeId, RegisterBeans, initDbAndRedis: true);

        var daemonRpcImpl = DiContainer.Global.MustGet<DaemonRpcImpl>();
        var mailService = DiContainer.Global.MustGet<MailService>();
        var playerMgrService = DiContainer.Global.MustGet<CenterPlayerInfoService>();
        daemonRpcImpl.OpsMailHandler = opsMailAsk => mailService.HandleOpsMailAsync(opsMailAsk);
        daemonRpcImpl.NodeMetricsProvider = () => (playerMgrService.GetAllOnlineSnapshots().Count, 0);

        var rpcServer = new RpcServer();
        try
        {
            var centerRpcImpl = DiContainer.Global.MustGet<CenterRpcImpl>();
            await rpcServer.StartAsync(
                serviceCollection => serviceCollection.AddSingleton(centerRpcImpl),
                endpointRouteBuilder => endpointRouteBuilder.MapGrpcService<CenterRpcImpl>());

            rpcServer.MarkReady();
            await NacosClient.Global.RegisterCurrentNodeAsync();
            CommonStart.MarkNodeStartedAndStartStats(shutdownToken);

            try { await Task.Delay(Timeout.Infinite, shutdownToken); }
            catch (OperationCanceledException) { }
        }
        finally
        {
            await CommonStart.ShutdownCommonAsync(rpcServer);
        }
    }
}
