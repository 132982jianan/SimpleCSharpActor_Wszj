using Common.Context;
using Common.Nacos;
using Portal.Modules.Game.Model;

namespace Portal.Modules.Game.Manager;

/*
 功能：Portal 入口服多区服路由、兼容网关地址分配与集群就绪汇总管理器。
 */
public sealed class GameRouteManager
{
    /*
     功能：（客户端 HTTP -> Portal）从 Nacos 服务视图校验集群就绪并返回首个可用普通区服 Game 节点公网地址。
     */
    public GameAddressResponse SelectGameAddress()
    {
        // 1. 从 Nacos 服务发现获取 Center 与普通区服 Game 节点列表，未就绪直接返回空地址
        var serviceDiscovery = NacosServiceDiscovery.Global;
        var centerCount = serviceDiscovery.GetNodes(NodeKind.Center).Count;
        var normalGameNodes = serviceDiscovery.GetNormalGameNodes();
        if (centerCount < 1 || normalGameNodes.Count < 1)
        {
            return new GameAddressResponse();
        }

        // 2. 选取首个可用普通区服节点并组装公网 IP 与端口响应
        var selectedNode = normalGameNodes[0];
        return new GameAddressResponse
        {
            Ip = selectedNode.PublicIp,
            Port = selectedNode.ExposedPublicPort
        };
    }

    /*
     功能：（客户端 HTTP -> Portal）从 Nacos 视图按负载返回可用普通区服 Game 节点列表与 WebSocket 地址。
     */
    public ServerListResponse GetServerList()
    {
        // 1. 从 Nacos 拉取普通区服节点列表并判定跨服集群是否就绪
        var serviceDiscovery = NacosServiceDiscovery.Global;
        var normalGameNodes = serviceDiscovery.GetNormalGameNodes();
        var crossReady = serviceDiscovery.GetNodes(NodeKind.Center).Count >= 1
            && serviceDiscovery.GetCrossGameNodes().Count >= 1;

        // 2. 将普通区服节点映射为客户端选服展示条目列表
        var serverEntries = new List<ServerSectorEntry>(normalGameNodes.Count);
        foreach (var nodeInfo in normalGameNodes)
        {
            serverEntries.Add(new ServerSectorEntry
            {
                SectorId = nodeInfo.NodeId.Id,
                SectorName = $"{nodeInfo.NodeId.Id}服",
                Ip = nodeInfo.PublicIp,
                Port = nodeInfo.ExposedPublicPort,
                WsUrl = nodeInfo.PublicWsUrl,
                Status = 1
            });
        }

        // 3. 封装区服列表与跨服就绪标记返回
        return new ServerListResponse
        {
            Servers = serverEntries,
            CrossReady = crossReady
        };
    }

    /*
     功能：（监控/探针 HTTP -> Portal）统计 Nacos 视图下普通区服、跨服与 Center 节点数量并输出集群就绪健康状态。
     */
    public HealthResponse GetHealthStatus()
    {
        // 1. 分别统计普通区服 Game、跨服 CrossGame 与 Center 节点存活数
        var serviceDiscovery = NacosServiceDiscovery.Global;
        var gameCount = serviceDiscovery.GetNormalGameNodes().Count;
        var crossGameCount = serviceDiscovery.GetCrossGameNodes().Count;
        var centerCount = serviceDiscovery.GetNodes(NodeKind.Center).Count;

        // 2. 计算跨服就绪与整体服务 UP/STARTING 状态并组装健康快照
        var crossReady = centerCount >= 1 && crossGameCount >= 1;
        var isReady = gameCount >= 1 && centerCount >= 1;
        return new HealthResponse
        {
            Status = isReady ? "UP" : "STARTING",
            GameCount = gameCount,
            CrossGameCount = crossGameCount,
            CenterCount = centerCount,
            CrossReady = crossReady
        };
    }
}
