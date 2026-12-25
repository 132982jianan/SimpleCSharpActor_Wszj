using Common.Context;
using Common.Di;
using Common.Time;
using Insight.Modules.Cluster.Model;
using Rpc;

namespace Insight.Modules.Cluster.Manager;

/*
 功能：Insight 集群节点健康巡检、全服配置热重载与运维跑马灯/邮件广播管理器。
 */
public sealed class ClusterInspectManager
{
    [Inject] private Common.Rpc.Cluster _cluster = null!;

    /*
     功能：（Insight HTTP -> 全集群各节点 DaemonRpc）并发巡检全集群节点实时运行状态与内存/在线人数。
     */
    public async Task<List<ClusterNodeStatusResponse>> InspectAllNodesAsync()
    {
        // 1. 并发调用全集群各节点 DaemonRpc.GetNodeStatus 采集实时状态
        var daemonResults = await _cluster.CallAllDaemonAsync((daemonRpcClient, callOptions) =>
            daemonRpcClient.GetNodeStatusAsync(new DaemonNodeStatusAsk(), callOptions));

        // 2. 逐节点组装可达运行指标或不可达兜底快照
        var systemNowMillis = GameClock.Global.SystemTimeMillis;
        var nodeStatusList = new List<ClusterNodeStatusResponse>(daemonResults.Count);
        foreach (var (nodeInfo, statusAnswer, errorMessage) in daemonResults)
        {
            if (statusAnswer is not null)
            {
                nodeStatusList.Add(new ClusterNodeStatusResponse
                {
                    NodeKind = nodeInfo.Kind.ToLowerName(),
                    NodeId = nodeInfo.NodeId.Id,
                    ServerType = statusAnswer.ServerType,
                    ProcessName = statusAnswer.ProcessName,
                    PrivateIp = nodeInfo.PrivateIp,
                    PrivateRpcPort = nodeInfo.PrivateRpcPort,
                    PublicIp = nodeInfo.PublicIp,
                    PublicPort = nodeInfo.ExposedPublicPort,
                    Reachable = true,
                    StartInstant = statusAnswer.StartInstant,
                    SystemTimeMillis = systemNowMillis,
                    GameTimeMillis = statusAnswer.LogicTimeMillis,
                    OffsetMillis = statusAnswer.LogicTimeMillis - systemNowMillis,
                    UsedMemoryMb = statusAnswer.RssBytes / (1024L * 1024L),
                    MaxMemoryMb = statusAnswer.MemoryLimitBytes / (1024L * 1024L),
                    AvailableProcessors = statusAnswer.CpuCores,
                    OnlinePlayers = statusAnswer.OnlinePlayers,
                    ActiveMaps = statusAnswer.ActiveMaps,
                    Error = string.Empty
                });
            }
            else
            {
                nodeStatusList.Add(new ClusterNodeStatusResponse
                {
                    NodeKind = nodeInfo.Kind.ToLowerName(),
                    NodeId = nodeInfo.NodeId.Id,
                    ServerType = nodeInfo.ServerType.ToLowerName(),
                    ProcessName = nodeInfo.ProcessName,
                    PrivateIp = nodeInfo.PrivateIp,
                    PrivateRpcPort = nodeInfo.PrivateRpcPort,
                    PublicIp = nodeInfo.PublicIp,
                    PublicPort = nodeInfo.ExposedPublicPort,
                    Reachable = false,
                    StartInstant = nodeInfo.StartInstant,
                    Error = errorMessage ?? "不可达"
                });
            }
        }

        // 3. 按节点类型与节点 ID 稳定排序后返回巡检清单
        return nodeStatusList.OrderBy(nodeStatus => nodeStatus.NodeKind).ThenBy(nodeStatus => nodeStatus.NodeId).ToList();
    }

    /*
     功能：（Insight HTTP -> 全集群各节点 DaemonRpc）并发通知全集群节点热重载 Luban 策划配置并汇总结果。
     */
    public async Task<List<NodeConfigReloadResponse>> ReloadAllConfigsAsync()
    {
        // 1. 并发向全集群各节点发起 DaemonRpc.ReloadConfig 请求
        var daemonResults = await _cluster.CallAllDaemonAsync((daemonRpcClient, callOptions) =>
            daemonRpcClient.ReloadConfigAsync(new DaemonReloadConfigAsk(), callOptions));

        // 2. 映射各节点热重载回执或错误信息并按节点顺序排序返回
        return daemonResults.Select(daemonResult => new NodeConfigReloadResponse
        {
            NodeKind = daemonResult.Node.Kind.ToLowerName(),
            NodeId = daemonResult.Node.NodeId.Id,
            Ok = daemonResult.Response?.Ok ?? false,
            Message = daemonResult.Response?.Message ?? daemonResult.Error ?? "不可达"
        }).OrderBy(reloadResult => reloadResult.NodeKind).ThenBy(reloadResult => reloadResult.NodeId).ToList();
    }

    /*
     功能：（Insight HTTP -> 全集群各节点 DaemonRpc）校验公告内容并广播全服跑马灯，汇总实际送达在线人数。
     */
    public async Task<OpsActionResponse> BroadcastMarqueeAsync(OpsMarqueeRequest opsMarqueeRequest)
    {
        // 1. 校验跑马灯公告内容非空
        if (string.IsNullOrWhiteSpace(opsMarqueeRequest.Content))
        {
            return new OpsActionResponse { Ok = false, Message = "跑马灯内容不能为空" };
        }

        // 2. 并发向全集群各节点广播跑马灯内容与优先级
        var daemonResults = await _cluster.CallAllDaemonAsync((daemonRpcClient, callOptions) =>
            daemonRpcClient.BroadcastMarqueeAsync(new DaemonMarqueeAsk
            {
                Content = opsMarqueeRequest.Content.Trim(),
                Priority = Math.Max(1, opsMarqueeRequest.Priority)
            }, callOptions));

        // 3. 累加各节点送达在线人数并返回广播结果
        var totalDelivered = daemonResults.Sum(daemonResult => daemonResult.Response?.DeliveredCount ?? 0);
        return new OpsActionResponse
        {
            Ok = true,
            Message = "全服跑马灯已广播",
            DeliveredCount = totalDelivered
        };
    }

    /*
     功能：（Insight HTTP -> 全集群 DaemonRpc / Center）校验邮件参数并下发运维补偿邮件，以 Center 处理回执为最终结果。
     */
    public async Task<OpsActionResponse> SendOpsMailAsync(OpsMailRequest opsMailRequest)
    {
        // 1. 校验运维邮件标题非空
        if (string.IsNullOrWhiteSpace(opsMailRequest.Title))
        {
            return new OpsActionResponse { Ok = false, Message = "邮件标题不能为空" };
        }

        // 2. 通过 DaemonRpc 下发运维邮件指令（由 Center 节点挂载的邮件处理器落库派发）
        var daemonResults = await _cluster.CallAllDaemonAsync((daemonRpcClient, callOptions) =>
            daemonRpcClient.SendOpsMailAsync(new DaemonOpsMailAsk
            {
                SectorId = opsMailRequest.SectorId,
                TargetRoleId = opsMailRequest.TargetRoleId,
                Title = opsMailRequest.Title.Trim(),
                Content = opsMailRequest.Content ?? string.Empty,
                AttachmentsSpec = opsMailRequest.AttachmentsSpec ?? string.Empty
            }, callOptions));

        // 3. 提取 Center 节点的处理结果作为最终运维响应返回
        var centerResult = daemonResults.FirstOrDefault(daemonResult => daemonResult.Node.Kind == NodeKind.Center);
        return new OpsActionResponse
        {
            Ok = centerResult.Response?.Ok ?? false,
            Message = centerResult.Response?.Message ?? centerResult.Error ?? "Center 节点不可达"
        };
    }
}
