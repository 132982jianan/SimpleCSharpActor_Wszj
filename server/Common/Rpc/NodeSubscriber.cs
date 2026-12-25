using System.Collections.Concurrent;
using Common.Context;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;

namespace Common.Rpc;

/// <summary>跨节点 gRPC GrpcChannel 与拦截器 CallInvoker 连接池（当目标节点地址或 StartInstant 变化时自动懒重建）</summary>
public sealed class NodeSubscriber : IDisposable
{
    private sealed record CachedChannel(string Addr, long StartInstant, GrpcChannel Channel, CallInvoker InterceptedInvoker);

    private readonly ConcurrentDictionary<(NodeKind Kind, int NodeId), CachedChannel> _channels = new();
    private readonly SocketsHttpHandler _httpHandler = new()
    {
        PooledConnectionIdleTimeout = Timeout.InfiniteTimeSpan,
        KeepAlivePingDelay = TimeSpan.FromSeconds(30),
        KeepAlivePingTimeout = TimeSpan.FromSeconds(10),
        EnableMultipleHttp2Connections = true
    };

    public static NodeSubscriber Global { get; } = new();

    private NodeSubscriber()
    {
    }

    public GrpcChannel GetChannel(NodeInfo nodeInfo)
    {
        return GetOrCreateCachedChannel(nodeInfo).Channel;
    }

    public CallInvoker GetCallInvoker(NodeInfo nodeInfo)
    {
        return GetOrCreateCachedChannel(nodeInfo).InterceptedInvoker;
    }

    private CachedChannel GetOrCreateCachedChannel(NodeInfo nodeInfo)
    {
        var channelKey = (nodeInfo.Kind, nodeInfo.NodeId.Id);
        var rpcAddress = nodeInfo.RpcAddr;

        if (_channels.TryGetValue(channelKey, out var existingChannel)
            && existingChannel.Addr == rpcAddress
            && existingChannel.StartInstant == nodeInfo.StartInstant)
        {
            return existingChannel;
        }

        var grpcChannel = GrpcChannel.ForAddress(rpcAddress, new GrpcChannelOptions
        {
            HttpHandler = _httpHandler,
            MaxReceiveMessageSize = 16 * 1024 * 1024,
            MaxSendMessageSize = 16 * 1024 * 1024
        });
        var interceptedInvoker = grpcChannel.Intercept(new RpcClientInterceptor(nodeInfo.ProcessName));
        var cachedChannel = new CachedChannel(rpcAddress, nodeInfo.StartInstant, grpcChannel, interceptedInvoker);

        if (_channels.TryGetValue(channelKey, out var previousChannel))
        {
            _channels[channelKey] = cachedChannel;
            try
            {
                previousChannel.Channel.Dispose();
            }
            catch
            {
            }
        }
        else
        {
            _channels[channelKey] = cachedChannel;
        }
        return cachedChannel;
    }

    public void Dispose()
    {
        foreach (var channelEntry in _channels)
        {
            try
            {
                channelEntry.Value.Channel.Dispose();
            }
            catch
            {
            }
        }
        _channels.Clear();
        _httpHandler.Dispose();
    }
}
