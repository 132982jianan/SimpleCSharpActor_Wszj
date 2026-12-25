using Center.Modules.ActorHandler;
using Center.Modules.Auction;
using Center.Modules.Auction.Manager;
using Center.Modules.CrossMapRoute;
using Center.Modules.CrossMapRoute.Manager;
using Center.Modules.Guild;
using Center.Modules.Guild.Manager;
using Center.Modules.Match;
using Center.Modules.Match.Manager;
using Center.Modules.Player;
using Center.Modules.Player.Manager;
using Center.Modules.SocialChat;
using Center.Modules.SocialChat.Manager;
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
        diContainer.Provide(new CenterPlayerMgrManager());            // 全服在线路由与跨节点推送管理器
        diContainer.ProvideService(new CenterPlayerMgrService());     // 全服在线路由领域服务
        diContainer.Provide(new CrossMapRouteManager());              // 跨服公共图分线与动态副本调度管理器
        diContainer.ProvideService(new CrossMapRouteService());       // 跨服地图分线路由领域服务
        diContainer.Provide(new GuildProtoManager());                 // 公会 Protobuf 协议组装管理器
        diContainer.Provide(new GuildManager());                      // 全服公会全生命周期管理器
        diContainer.ProvideService(new GuildService());               // 公会领域服务
        diContainer.Provide(new AuctionProtoManager());               // 拍卖行 Protobuf 协议组装管理器
        diContainer.Provide(new AuctionManager());                    // 分区拍卖行串行撮合与清算管理器
        diContainer.ProvideService(new AuctionService());             // 拍卖行领域服务
        diContainer.Provide(new TeamManager());                       // 跨服组队生命周期管理器
        diContainer.ProvideService(new TeamService());                // 跨服组队领域服务
        diContainer.Provide(new MatchManager());                      // 跨服副本与竞技场匹配管理器
        diContainer.ProvideService(new MatchService());               // 跨服匹配领域服务
        diContainer.Provide(new SocialChatManager());                 // 好友黑名单、多频道聊天与运维邮件管理器
        diContainer.ProvideService(new SocialChatService());          // 社交聊天与运维邮件领域服务
        diContainer.Provide(new WorldBossManager());                  // 世界 Boss 排期与公告管理器
        diContainer.ProvideService(new WorldBossService());           // 世界 Boss 领域服务

        diContainer.ProvideActorHandler(new CenterPlayerMgrActorHandler()); // CenterPlayerMgrActor 绑定器
        diContainer.ProvideActorHandler(new CrossMapRouteActorHandler());   // CrossMapRouteActor 绑定器
        diContainer.ProvideActorHandler(new GuildMgrActorHandler());        // GuildMgrActor 绑定器
        diContainer.ProvideActorHandler(new AuctionActorHandler());         // AuctionActor 绑定器
        diContainer.ProvideActorHandler(new TeamMgrActorHandler());         // TeamMgrActor 绑定器
        diContainer.ProvideActorHandler(new MatchActorHandler());           // MatchActor 绑定器
        diContainer.ProvideActorHandler(new WorldBossActorHandler());       // WorldBossActor 绑定器
        diContainer.Provide(new CenterRpcImpl());                           // Center 节点 gRPC 服务实现
    }

    public static async Task RunAsync(NodeId nodeId, CancellationToken shutdownToken)
    {
        await CommonStart.BootCommonAsync(NodeKind.Center, nodeId, RegisterBeans, initDbAndRedis: true);

        var daemonRpcImpl = DiContainer.Global.MustGet<DaemonRpcImpl>();
        var socialChatService = DiContainer.Global.MustGet<SocialChatService>();
        var playerMgrService = DiContainer.Global.MustGet<CenterPlayerMgrService>();
        daemonRpcImpl.OpsMailHandler = opsMailAsk => socialChatService.HandleOpsMailAsync(opsMailAsk);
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
