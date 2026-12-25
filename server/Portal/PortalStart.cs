using Common;
using Common.Context;
using Common.Di;
using Common.Http;
using Common.Nacos;
using Common.Rpc;
using Portal.Modules.Game;
using Portal.Modules.Game.Controller;
using Portal.Modules.Game.Manager;

namespace Portal;

/// <summary>Portal 入口服唯一启动与优雅停机入口</summary>
public static class PortalStart
{
    public static void RegisterBeans(DiContainer diContainer)
    {
        diContainer.Provide(new GameRouteManager());        // Portal 区服列表与集群就绪管理器
        diContainer.ProvideService(new GameRouteService()); // Portal 区服路由与健康检查服务
        diContainer.Provide(new GameAddressController());   // GET /game 兼容地址控制器
        diContainer.Provide(new ServerListController());    // GET /servers 多区服列表控制器
        diContainer.Provide(new HealthController());        // GET /health 健康检查控制器
    }

    public static async Task RunAsync(NodeId nodeId, CancellationToken shutdownToken)
    {
        await CommonStart.BootCommonAsync(NodeKind.Portal, nodeId, RegisterBeans, initDbAndRedis: false);

        var rpcServer = new RpcServer();
        var httpServer = new HttpServer();
        try
        {
            await rpcServer.StartAsync();

            var diContainer = DiContainer.Global;
            IHttpController[] controllers =
            [
                diContainer.MustGet<GameAddressController>(),
                diContainer.MustGet<ServerListController>(),
                diContainer.MustGet<HealthController>()
            ];
            await httpServer.StartAsync(NodeContext.SelfNodeInfo.PublicHttpPort, controllers);

            rpcServer.MarkReady();
            await NacosClient.Global.RegisterCurrentNodeAsync();
            CommonStart.MarkNodeStartedAndStartStats(shutdownToken);

            try { await Task.Delay(Timeout.Infinite, shutdownToken); }
            catch (OperationCanceledException) { }
        }
        finally
        {
            await CommonStart.ShutdownCommonAsync(rpcServer, async () =>
            {
                await httpServer.StopAsync();
                await httpServer.DisposeAsync();
            });
        }
    }
}
