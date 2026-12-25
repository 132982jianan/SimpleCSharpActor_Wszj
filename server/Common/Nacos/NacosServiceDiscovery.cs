using System.Collections.Concurrent;
using Common.Context;
using Nacos.V2;
using Nacos.V2.Naming.Dtos;
using Nacos.V2.Naming.Event;

namespace Common.Nacos;

/// <summary>集群节点实时发现与轮询负载均衡视图（支持区分 normal 与 cross 两类 Game 节点）</summary>
public sealed class NacosServiceDiscovery
{
    private readonly ConcurrentDictionary<NodeKind, IReadOnlyList<NodeInfo>> _cache = new();
    private readonly ConcurrentDictionary<string, long> _roundRobinCounters = new();
    private readonly List<Action<NodeKind, IReadOnlyList<NodeInfo>>> _subscribers = new();
    private readonly object _subscriberLock = new();
    private CancellationTokenSource? _pollCancellationSource;

    public static NacosServiceDiscovery Global { get; } = new();

    private NacosServiceDiscovery()
    {
        foreach (var nodeKind in NodeKindExtensions.AllKinds)
        {
            _cache[nodeKind] = Array.Empty<NodeInfo>();
        }
    }

    public async Task StartAsync()
    {
        var nacosClient = NacosClient.Global;
        foreach (var nodeKind in NodeKindExtensions.AllKinds)
        {
            await RefreshKindAsync(nodeKind);
            var capturedNodeKind = nodeKind;
            await nacosClient.Naming.Subscribe(nodeKind.ServiceName(), nacosClient.Group, new KindEventListener(capturedNodeKind, this));
        }

        _pollCancellationSource = new CancellationTokenSource();
        var cancellationToken = _pollCancellationSource.Token;
        _ = Task.Run(async () =>
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
                    foreach (var nodeKind in NodeKindExtensions.AllKinds)
                    {
                        await RefreshKindAsync(nodeKind);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception exception)
                {
                    Serilog.Log.Debug(exception, "NacosServiceDiscovery 周期刷新异常");
                }
            }
        }, cancellationToken);

        Serilog.Log.Information("NacosServiceDiscovery 启动并订阅全部 4 类节点完成");
    }

    public void Stop()
    {
        _pollCancellationSource?.Cancel();
    }

    public void Subscribe(Action<NodeKind, IReadOnlyList<NodeInfo>> onNodesChanged)
    {
        lock (_subscriberLock)
        {
            _subscribers.Add(onNodesChanged);
        }
    }

    private async Task RefreshKindAsync(NodeKind nodeKind)
    {
        try
        {
            var serviceInstances = await NacosClient.Global.GetInstancesAsync(nodeKind);
            UpdateInstances(nodeKind, serviceInstances);
        }
        catch (Exception exception)
        {
            Serilog.Log.Debug(exception, "拉取节点 {Kind} 列表失败", nodeKind);
        }
    }

    internal void UpdateInstances(NodeKind nodeKind, IEnumerable<Instance>? serviceInstances)
    {
        var nodeInfos = new List<NodeInfo>();
        if (serviceInstances is not null)
        {
            foreach (var serviceInstance in serviceInstances)
            {
                if (!serviceInstance.Healthy || !serviceInstance.Enabled)
                {
                    continue;
                }
                var nodeInfo = NodeInfo.FromNacosMetadata(serviceInstance.Ip, serviceInstance.Port, serviceInstance.Metadata);
                if (nodeInfo is not null)
                {
                    nodeInfos.Add(nodeInfo);
                }
            }
        }
        nodeInfos.Sort((leftNode, rightNode) => leftNode.NodeId.Id.CompareTo(rightNode.NodeId.Id));

        _cache[nodeKind] = nodeInfos;

        List<Action<NodeKind, IReadOnlyList<NodeInfo>>> subscriberCallbacks;
        lock (_subscriberLock)
        {
            subscriberCallbacks = _subscribers.ToList();
        }
        foreach (var callback in subscriberCallbacks)
        {
            try
            {
                callback(nodeKind, nodeInfos);
            }
            catch (Exception exception)
            {
                Serilog.Log.Warning(exception, "NacosServiceDiscovery 变更回调异常");
            }
        }
    }

    public IReadOnlyList<NodeInfo> GetNodes(NodeKind nodeKind)
    {
        return _cache.TryGetValue(nodeKind, out var cachedNodes) ? cachedNodes : Array.Empty<NodeInfo>();
    }

    public IReadOnlyList<NodeInfo> GetNormalGameNodes()
    {
        return GetNodes(NodeKind.Game).Where(nodeInfo => nodeInfo.ServerType == GameServerType.Normal).ToList();
    }

    public IReadOnlyList<NodeInfo> GetCrossGameNodes()
    {
        return GetNodes(NodeKind.Game).Where(nodeInfo => nodeInfo.ServerType == GameServerType.Cross).ToList();
    }

    public NodeInfo? GetNode(NodeKind nodeKind, int nodeId)
    {
        return GetNodes(nodeKind).FirstOrDefault(nodeInfo => nodeInfo.NodeId.Id == nodeId);
    }

    public NodeInfo? ChooseSingle(NodeKind nodeKind)
    {
        return GetNodes(nodeKind).FirstOrDefault();
    }

    public NodeInfo? ChooseCrossGame()
    {
        var crossNodes = GetCrossGameNodes();
        if (crossNodes.Count == 0)
        {
            return null;
        }
        var counter = _roundRobinCounters.AddOrUpdate("cross-game", 1, (_, prev) => prev + 1);
        return crossNodes[(int)((counter - 1) % crossNodes.Count)];
    }

    public NodeInfo? ChooseRoundRobin(NodeKind nodeKind)
    {
        var nodeList = GetNodes(nodeKind);
        if (nodeList.Count == 0)
        {
            return null;
        }
        var key = nodeKind.ToLowerName();
        var counter = _roundRobinCounters.AddOrUpdate(key, 1, (_, prev) => prev + 1);
        return nodeList[(int)((counter - 1) % nodeList.Count)];
    }

    public IReadOnlyList<NodeInfo> GetAllNodes()
    {
        var allNodes = new List<NodeInfo>();
        foreach (var nodeKind in NodeKindExtensions.AllKinds)
        {
            allNodes.AddRange(GetNodes(nodeKind));
        }
        return allNodes;
    }

    private sealed class KindEventListener : IEventListener
    {
        private readonly NodeKind _nodeKind;
        private readonly NacosServiceDiscovery _discovery;

        public KindEventListener(NodeKind nodeKind, NacosServiceDiscovery discovery)
        {
            _nodeKind = nodeKind;
            _discovery = discovery;
        }

        public Task OnEvent(IEvent @event)
        {
            if (@event is InstancesChangeEvent instancesChangeEvent)
            {
                _discovery.UpdateInstances(_nodeKind, instancesChangeEvent.Hosts);
            }
            return Task.CompletedTask;
        }
    }
}
