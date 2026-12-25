using System.Diagnostics;
using Common.Context;
using Common.Di;
using Common.Modules.Config;
using Common.Modules.GameTime;
using Common.Time;
using Grpc.Core;
using Rpc;

namespace Common.Rpc;

/*
 功能：全集群通用节点运维 gRPC 服务实现（受理 Insight 下发的逻辑调时、节点巡检、配置热重载、跑马灯与运维邮件指令）。
 */
public sealed class DaemonRpcImpl : DaemonRpcService.DaemonRpcServiceBase
{
    [Inject] private GameTimeService _gameTimeService = null!;
    [Inject] private ConfigService _configService = null!;

    public Func<(int OnlinePlayers, int ActiveMaps)>? NodeMetricsProvider { get; set; }
    public Func<string, int, Task<int>>? MarqueeHandler { get; set; }
    public Func<DaemonOpsMailAsk, Task<(bool Ok, string Message)>>? OpsMailHandler { get; set; }

    /*
     功能：（Insight -> 本节点 DaemonRpcImpl）受理全集群逻辑时钟调时请求，换算偏移并更新本地逻辑时钟。
     */
    public override Task<DaemonUpdateTimeAnswer> UpdateGameTime(
        DaemonUpdateTimeAsk daemonUpdateTimeAsk,
        ServerCallContext serverCallContext)
    {
        // 1. 按目标逻辑时间戳与本机系统时间差值换算目标偏移量
        var targetOffsetMillis = daemonUpdateTimeAsk.TargetTimeMillis - GameClock.Global.SystemTimeMillis;

        // 2. 通过本地时钟服务应用偏移并组装调时回执
        var (applied, currentOffset, message) = _gameTimeService.ApplyLocalOffset(targetOffsetMillis, forceReset: false);
        return Task.FromResult(new DaemonUpdateTimeAnswer
        {
            Ok = applied,
            CurrentTimeMillis = GameClock.Global.NowMillis,
            OffsetMillis = currentOffset,
            Message = message
        });
    }

    /*
     功能：（Insight -> 本节点 DaemonRpcImpl）受理全集群逻辑时钟重置请求，强制将本地偏移归零。
     */
    public override Task<DaemonResetTimeAnswer> ResetGameTime(
        DaemonResetTimeAsk daemonResetTimeAsk,
        ServerCallContext serverCallContext)
    {
        // 1. 强制将本地逻辑时钟偏移重置归零
        var (applied, _, message) = _gameTimeService.ApplyLocalOffset(0L, forceReset: true);

        // 2. 返回重置结果与当前逻辑时间戳
        return Task.FromResult(new DaemonResetTimeAnswer
        {
            Ok = applied,
            CurrentTimeMillis = GameClock.Global.NowMillis,
            Message = message
        });
    }

    /*
     功能：（Insight -> 本节点 DaemonRpcImpl）采集本节点网络配置、逻辑时钟、进程内存、CPU 与在线/场景运行指标。
     */
    public override Task<DaemonNodeStatusAnswer> GetNodeStatus(
        DaemonNodeStatusAsk daemonNodeStatusAsk,
        ServerCallContext serverCallContext)
    {
        // 1. 获取本节点注册元信息及业务层挂载的在线玩家数、活跃场景数
        var nodeInfo = NodeContext.TrySelfNodeInfo;
        var (onlinePlayers, activeMaps) = NodeMetricsProvider is not null ? NodeMetricsProvider() : (0, 0);

        // 2. 采集进程内存、CPU 核数与逻辑时钟并组装巡检快照返回
        return Task.FromResult(new DaemonNodeStatusAnswer
        {
            Kind = NodeContext.Kind.ToLowerName(),
            NodeId = NodeContext.NodeId.Id,
            ServerType = NodeContext.ServerType.ToLowerName(),
            ProcessName = NodeContext.ProcessName,
            PrivateIp = nodeInfo?.PrivateIp ?? string.Empty,
            PrivateRpcPort = nodeInfo?.PrivateRpcPort ?? 0,
            PublicIp = nodeInfo?.PublicIp ?? string.Empty,
            PublicPort = nodeInfo?.ExposedPublicPort ?? 0,
            StartInstant = NodeContext.StartInstant,
            LogicTimeMillis = GameClock.Global.NowMillis,
            RssBytes = Process.GetCurrentProcess().WorkingSet64,
            MemoryLimitBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
            CpuCores = Environment.ProcessorCount,
            OnlinePlayers = onlinePlayers,
            ActiveMaps = activeMaps
        });
    }

    /*
     功能：（Insight -> 本节点 DaemonRpcImpl）受理全服配置热重载指令，原子刷新本节点 Luban 配置表并返回执行结果。
     */
    public override async Task<DaemonReloadConfigAnswer> ReloadConfig(
        DaemonReloadConfigAsk daemonReloadConfigAsk,
        ServerCallContext serverCallContext)
    {
        // 1. 调用本节点配置服务执行原子热重载并返回成功摘要
        try
        {
            var reloadMessage = await _configService.LoadOrReloadAsync();
            return new DaemonReloadConfigAnswer
            {
                Ok = true,
                Message = reloadMessage
            };
        }
        catch (Exception exception)
        {
            // 2. 捕获异常并回传失败信息，避免热重载失败导致 RPC 异常中断
            return new DaemonReloadConfigAnswer
            {
                Ok = false,
                Message = exception.Message
            };
        }
    }

    /*
     功能：（Insight -> 本节点 DaemonRpcImpl）受理全服跑马灯广播请求，转发至本节点挂载的在线会话广播处理器。
     */
    public override async Task<DaemonMarqueeAnswer> BroadcastMarquee(
        DaemonMarqueeAsk daemonMarqueeAsk,
        ServerCallContext serverCallContext)
    {
        // 1. 未挂载跑马灯处理器的非网关节点直接返回 0 送达
        if (MarqueeHandler is null)
        {
            return new DaemonMarqueeAnswer { Ok = true, DeliveredCount = 0 };
        }

        // 2. 调用挂载的广播处理器推送给在线玩家并回传实际送达人数
        var deliveredCount = await MarqueeHandler(daemonMarqueeAsk.Content, daemonMarqueeAsk.Priority);
        return new DaemonMarqueeAnswer { Ok = true, DeliveredCount = deliveredCount };
    }

    /*
     功能：（Insight -> 本节点 DaemonRpcImpl）受理运维补偿邮件下发请求，委托给本节点挂载的邮件发放处理器执行。
     */
    public override async Task<DaemonOpsMailAnswer> SendOpsMail(
        DaemonOpsMailAsk daemonOpsMailAsk,
        ServerCallContext serverCallContext)
    {
        // 1. 未挂载运维邮件处理器的非 Center 节点直接返回未支持提示
        if (OpsMailHandler is null)
        {
            return new DaemonOpsMailAnswer { Ok = false, Message = "当前节点未挂载运维邮件处理器" };
        }

        // 2. 委托给运维邮件处理器完成落库派发并回传执行结果
        var (ok, message) = await OpsMailHandler(daemonOpsMailAsk);
        return new DaemonOpsMailAnswer { Ok = ok, Message = message };
    }
}
