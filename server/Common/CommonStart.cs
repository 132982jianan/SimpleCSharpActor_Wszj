using System.Diagnostics;
using Common.Actor;
using Common.Config;
using Common.Context;
using Common.Di;
using Common.Lifecycle;
using Common.Log;
using Common.Modules.Config;
using Common.Modules.Event;
using Common.Modules.GameTime;
using Common.Modules.Id;
using Common.Modules.Mail;
using Common.Modules.Rank;
using Common.Modules.Shop;
using Common.Mongo;
using Common.Nacos;
using Common.Redis;
using Common.Rpc;
using Serilog;

namespace Common;

/// <summary>公共基座统一启动与优雅停机引导器（全部 4 类节点共享 10 步启动协议）</summary>
public static class CommonStart
{
    private static ServiceLifecycle? _lifecycle;

    /// <summary>注册 Common 层全部基础设施 Bean 与 Service</summary>
    public static void RegisterCommonBeans(DiContainer diContainer)
    {
        diContainer.Provide(new ActorManager());             // 全局组合式 Protobuf Actor 管理器
        diContainer.Provide(Cluster.Global);                 // 跨节点显式 gRPC 调用门面
        diContainer.Provide(new ConfigManager());            // Luban JSON 原子加载与热重载管理器
        diContainer.ProvideService(new MmoConfigModule());   // MMO 全量策划配置无锁快照
        diContainer.ProvideService(new GlobalConfigModule()); // 全局常量策划配置无锁快照
        diContainer.ProvideService(new ShopConfigModule());   // 多页签商城策划配置无锁快照
        diContainer.ProvideService(new RankConfigModule());   // 多维排行榜策划配置无锁快照
        diContainer.ProvideService(new ConfigService());      // 策划配置加载与热重载服务
        diContainer.ProvideService(new EventService());       // 进程内顺序异步事件总线
        diContainer.Provide(new GameTimeOffsetManager());    // 分布式逻辑时钟 Redis 偏移管理器
        diContainer.ProvideService(new GameTimeService());    // 分布式逻辑时钟服务
        diContainer.ProvideService(new IdService());          // 分布式发号服务（单 MongoDB 序列 + 内存 IdGroup）
        diContainer.Provide(new MailProtoManager());          // 跨节点邮件 Protobuf 协议组装管理器
        diContainer.ProvideService(new RankRedisManager());   // 排行榜 Redis ZSet 存取管理器
        diContainer.Provide(new DaemonRpcImpl());            // 全集群通用节点运维 gRPC 服务实现
    }

    /// <summary>执行前 9 步统一初始化（第 10 步由具体节点启动接入层后调用 MarkReady 与 RegisterCurrentNode）</summary>
    public static async Task BootCommonAsync(
        NodeKind nodeKind,
        NodeId nodeId,
        Action<DiContainer> registerNodeBeans,
        bool initDbAndRedis = true,
        GameServerType serverType = GameServerType.Normal)
    {
        // Step 1: 身份与日志初始化
        NodeContext.InitIdentity(nodeKind, nodeId, serverType);
        LogInit.Init(NodeContext.ProcessName);
        Serilog.Log.Information("========== 正在启动节点 {Process} (kind={Kind}, id={Id}, serverType={ServerType}) ==========",
            NodeContext.ProcessName, nodeKind.ToLowerName(), nodeId.Id, NodeContext.ServerType.ToLowerName());

        // Step 2: 注册公共与节点 Bean、一次性反射注入与强校验 + ServiceLifecycle 阶段一
        var diContainer = DiContainer.Global;
        RegisterCommonBeans(diContainer);
        registerNodeBeans(diContainer);
        diContainer.InjectAllAndValidate();

        _lifecycle = new ServiceLifecycle(diContainer);
        await _lifecycle.InitAsync();

        // Step 3: 初始化 NacosClient 并等待 rnacos 就绪
        await NacosClient.InitAsync();

        // Step 4: 加载 Luban 策划表与 net.yml 并构建 NodeInfo
        await diContainer.MustGet<ConfigService>().LoadOrReloadAsync();
        var netConfig = await ConfigLoader.LoadNetConfigAsync();
        var nodeInfo = netConfig.BuildNodeInfo(nodeKind, nodeId, NodeContext.ServerType, NodeContext.StartInstant, NodeContext.ProcessName);
        NodeContext.InitNodeInfo(nodeInfo);
        Serilog.Log.Information("NodeInfo 初始化完成: private={Private}:{Rpc}, public={Public}:{PubPort}, serverType={ServerType}",
            nodeInfo.PrivateIp, nodeInfo.PrivateRpcPort, nodeInfo.PublicIp, nodeInfo.ExposedPublicPort, nodeInfo.ServerType.ToLowerName());

        if (initDbAndRedis)
        {
            // Step 5: 单 MongoDB 共享库连接与索引初始化
            await MongoClientWrapper.InitAsync();
            await GameDb.StartAsync();

            // Step 6: Redis 连接与分布式逻辑时钟偏移恢复
            await RedisManager.InitAsync();
            await diContainer.MustGet<GameTimeService>().LoadOffsetAsync();

            // Step 7: 加载全服 GlobalDb 分区码与首次开服时间
            await GlobalDb.LoadAsync();
        }

        // Step 8: 启动 Nacos 服务发现视图并订阅全集群 4 类节点
        await NacosServiceDiscovery.Global.StartAsync();

        // Step 9: ServiceLifecycle 阶段二（注册全部 ActorHandler 与业务定时任务）
        await _lifecycle.StartAsync();
    }

    /// <summary>节点接入层与 Nacos 注册全部完成后打印一次性启动成功横幅与多行启动信息看板（对标 SimpleRustActor）</summary>
    public static void MarkNodeStartedAndStartStats(CancellationToken shutdownToken)
    {
        var selfNodeInfo = NodeContext.SelfNodeInfo;
        var processName = selfNodeInfo.ProcessName;
        var bootElapsedMillis = Math.Max(0L, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - NodeContext.StartInstant);

        var currentProcess = Process.GetCurrentProcess();
        var workingSetMb = currentProcess.WorkingSet64 / (1024L * 1024L);
        var managedHeapMb = GC.GetTotalMemory(forceFullCollection: false) / (1024L * 1024L);
        var threadCount = currentProcess.Threads.Count;

        var publicWsLine = selfNodeInfo.Kind == NodeKind.Game && selfNodeInfo.PublicWsPort > 0
            ? $"ws://{selfNodeInfo.PublicIp}:{selfNodeInfo.ExposedPublicPort}/ws (listenPort={selfNodeInfo.PublicWsPort}, exposedPort={selfNodeInfo.ExposedPublicPort}, offset={selfNodeInfo.PortOffset})"
            : "- (port=0)";
        var publicHttpLine = selfNodeInfo.Kind is NodeKind.Portal or NodeKind.Insight && selfNodeInfo.PublicHttpPort > 0
            ? $"http://{selfNodeInfo.PublicIp}:{selfNodeInfo.ExposedPublicPort} (listenPort={selfNodeInfo.PublicHttpPort}, exposedPort={selfNodeInfo.ExposedPublicPort}, offset={selfNodeInfo.PortOffset})"
            : "- (port=0)";

        var nacosClient = NacosClient.TryGlobal;
        var nacosServer = nacosClient?.ServerAddress ?? "-";
        var nacosGroup = nacosClient?.Group ?? "-";
        var (beanCount, serviceCount, actorHandlerCount) = DiContainer.Global.SnapshotCounts();

        var actorManager = DiContainer.Global.TryGet<ActorManager>();
        var actorSummary = "none";
        if (actorManager is not null)
        {
            var actorCounts = actorManager.SnapshotActiveGroupCounts();
            if (actorCounts.Count > 0)
            {
                actorSummary = string.Join(", ", actorCounts.OrderBy(entry => entry.Key).Select(entry => $"{entry.Key}={entry.Value}"));
            }
        }

        var discovery = NacosServiceDiscovery.Global;
        var portalCount = discovery.GetNodes(NodeKind.Portal).Count;
        var centerCount = discovery.GetNodes(NodeKind.Center).Count;
        var normalGameCount = discovery.GetNormalGameNodes().Count;
        var crossGameCount = discovery.GetCrossGameNodes().Count;
        var insightCount = discovery.GetNodes(NodeKind.Insight).Count;

        // 本节点刚刚注册完成，Nacos 订阅推送存在毫秒级延迟，统计本节点自身避免出现 0 节点误判
        if (selfNodeInfo.Kind == NodeKind.Portal && portalCount == 0)
        {
            portalCount = 1;
        }
        else if (selfNodeInfo.Kind == NodeKind.Center && centerCount == 0)
        {
            centerCount = 1;
        }
        else if (selfNodeInfo.Kind == NodeKind.Game && selfNodeInfo.ServerType == GameServerType.Normal && normalGameCount == 0)
        {
            normalGameCount = 1;
        }
        else if (selfNodeInfo.Kind == NodeKind.Game && selfNodeInfo.ServerType == GameServerType.Cross && crossGameCount == 0)
        {
            crossGameCount = 1;
        }
        else if (selfNodeInfo.Kind == NodeKind.Insight && insightCount == 0)
        {
            insightCount = 1;
        }
        var totalNodes = portalCount + centerCount + normalGameCount + crossGameCount + insightCount;

        var startupBoard =
            $"\n============================================================\n" +
            $"================ {processName} 启动成功!!! ================\n" +
            $"============================================================\n" +
            $"  process       : {processName} (kind={selfNodeInfo.Kind.ToLowerName()}, serverType={selfNodeInfo.ServerType.ToLowerName()}, nodeId={selfNodeInfo.NodeId.Id}, pid={Environment.ProcessId})\n" +
            $"  privateRpc    : {selfNodeInfo.PrivateIp}:{selfNodeInfo.PrivateRpcPort} (port={selfNodeInfo.PrivateRpcPort})\n" +
            $"  publicWs      : {publicWsLine}\n" +
            $"  publicHttp    : {publicHttpLine}\n" +
            $"  nacos         : {nacosServer} (service={selfNodeInfo.Kind.ToLowerName()}, group={nacosGroup})\n" +
            $"  diSummary     : beans={beanCount}, services={serviceCount}, actorHandlers={actorHandlerCount}\n" +
            $"  actors        : {actorSummary}\n" +
            $"  clusterNodes  : portal={portalCount}, center={centerCount}, game={normalGameCount}, cross={crossGameCount}, insight={insightCount} (total={totalNodes})\n" +
            $"  runtime       : mem={workingSetMb}MB (heap={managedHeapMb}MB), threads={threadCount}, cpu={Environment.ProcessorCount}\n" +
            $"  startupCost   : {bootElapsedMillis} ms\n" +
            $"============================================================";

        Serilog.Log.Information("{StartupBoard}", startupBoard);
    }

    /// <summary>逆序优雅停机</summary>
    public static async Task ShutdownCommonAsync(RpcServer? rpcServer, Func<Task>? stopNodeIngressAsync = null)
    {
        Serilog.Log.Information("========== 开始优雅关闭节点 {Process} ==========", NodeContext.ProcessName);

        if (NacosClient.TryGlobal is { } activeNacosClient)
        {
            await activeNacosClient.DeregisterCurrentNodeAsync();
        }
        NacosServiceDiscovery.Global.Stop();

        if (stopNodeIngressAsync is not null)
        {
            try
            {
                await stopNodeIngressAsync();
            }
            catch (Exception exception)
            {
                Serilog.Log.Warning(exception, "停止节点接入层异常");
            }
        }

        if (rpcServer is not null)
        {
            await rpcServer.StopAsync();
        }

        if (_lifecycle is not null)
        {
            await _lifecycle.ShutdownAsync();
        }

        await Cluster.Global.ShutdownAsync();
        NodeSubscriber.Global.Dispose();
        if (RedisManager.TryGlobal is { } activeRedisManager)
        {
            await activeRedisManager.DisposeAsync();
        }

        if (NacosClient.TryGlobal is { } closingNacosClient)
        {
            await closingNacosClient.DisposeAsync();
        }

        Serilog.Log.Information("========== 节点 {Process} 已优雅关闭 ==========", NodeContext.ProcessName);
        await Serilog.Log.CloseAndFlushAsync();
    }
}
