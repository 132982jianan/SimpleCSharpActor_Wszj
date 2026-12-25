using System.Diagnostics;
using System.Threading.Channels;
using Common.Context;
using Common.Log;
using Common.Nacos;
using Grpc.Core;
using Rpc;

namespace Common.Rpc;

/// <summary>
/// 跨进程 gRPC 显式调用门面（对齐 Kt / Java 版架构）：
/// - Call*Async：发起同步等待 RPC 前先执行同分片因果屏障，杜绝后发 Call 反超先发 Post；
/// - Post*：按 (callerOrigin, nodeKind, targetNodeId) 哈希路由至 64 分片 Channel 串行通道，保序发射且不阻塞调用方 Actor；
/// - ShutdownAsync：停服关闭 gRPC 连接池前优雅排空全部在途异步 Post（默认 3 秒超时）。
/// </summary>
public sealed class Cluster
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DefaultDrainTimeout = TimeSpan.FromSeconds(3);
    private const int PostLaneCount = 64;

    private static readonly AsyncLocal<int?> CurrentLaneIndexHolder = new();

    private readonly object _laneInitLock = new();
    private volatile PostLane[]? _postLanes;

    public static Cluster Global { get; } = new();

    private sealed class PostTask
    {
        public string CallerOrigin { get; }

        public Func<Task> ActionAsync { get; }

        public PostTask(string callerOrigin, Func<Task> actionAsync)
        {
            CallerOrigin = callerOrigin;
            ActionAsync = actionAsync;
        }
    }

    private sealed class PostLane
    {
        private readonly int _laneIndex;
        private readonly Channel<PostTask> _channel;
        private readonly CancellationTokenSource _cancellationTokenSource = new();
        private readonly Task _workerTask;
        private int _pendingCount;
        private int _closed;

        public PostLane(int laneIndex)
        {
            _laneIndex = laneIndex;
            _channel = Channel.CreateUnbounded<PostTask>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });
            _workerTask = Task.Run(RunLoopAsync);
        }

        public void Enqueue(PostTask postTask)
        {
            if (Volatile.Read(ref _closed) != 0)
            {
                return;
            }
            Interlocked.Increment(ref _pendingCount);
            if (!_channel.Writer.TryWrite(postTask))
            {
                Interlocked.Decrement(ref _pendingCount);
            }
        }

        /// <summary>
        /// 因果屏障：若当前 (callerOrigin -> targetNode) 分片通道内仍有在途异步 Post，
        /// 则在发起同步 Call 前等待先发 Post 全部执行完毕，杜绝后发 Call 反超先发 Post。
        /// </summary>
        public async Task FlushBarrierAsync(TimeSpan timeout)
        {
            if (Volatile.Read(ref _closed) != 0
                || Volatile.Read(ref _pendingCount) <= 0
                || CurrentLaneIndexHolder.Value == _laneIndex)
            {
                return;
            }

            var barrierCompletionSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var barrierTask = new PostTask(string.Empty, () =>
            {
                barrierCompletionSource.TrySetResult();
                return Task.CompletedTask;
            });

            Interlocked.Increment(ref _pendingCount);
            if (!_channel.Writer.TryWrite(barrierTask))
            {
                Interlocked.Decrement(ref _pendingCount);
                return;
            }

            using var linkedCancellationSource = CancellationTokenSource.CreateLinkedTokenSource(_cancellationTokenSource.Token);
            linkedCancellationSource.CancelAfter(timeout);
            try
            {
                await barrierCompletionSource.Task.WaitAsync(linkedCancellationSource.Token);
            }
            catch (OperationCanceledException)
            {
                Serilog.Log.Warning("Cluster.FlushBarrierAsync 等待超时或通道已关闭: laneIndex={LaneIndex}", _laneIndex);
            }
        }

        public void Close()
        {
            if (Interlocked.CompareExchange(ref _closed, 1, 0) == 0)
            {
                _channel.Writer.TryComplete();
            }
        }

        public async Task AwaitDrainAsync(TimeSpan remainingTimeout)
        {
            var effectiveTimeout = remainingTimeout > TimeSpan.Zero ? remainingTimeout : TimeSpan.FromMilliseconds(1);
            try
            {
                await _workerTask.WaitAsync(effectiveTimeout);
            }
            catch (TimeoutException)
            {
                Serilog.Log.Warning("Cluster.PostLane 排空超时，强制取消剩余任务: laneIndex={LaneIndex}", _laneIndex);
                _cancellationTokenSource.Cancel();
                try
                {
                    await _workerTask;
                }
                catch (OperationCanceledException)
                {
                }
            }
            finally
            {
                _cancellationTokenSource.Dispose();
            }
        }

        private async Task RunLoopAsync()
        {
            var previousLaneIndex = CurrentLaneIndexHolder.Value;
            CurrentLaneIndexHolder.Value = _laneIndex;
            try
            {
                while (await _channel.Reader.WaitToReadAsync(_cancellationTokenSource.Token))
                {
                    while (_channel.Reader.TryRead(out var postTask))
                    {
                        try
                        {
                            if (string.IsNullOrEmpty(postTask.CallerOrigin))
                            {
                                await postTask.ActionAsync();
                            }
                            else
                            {
                                using var originScope = CallOrigin.Scope(postTask.CallerOrigin);
                                await postTask.ActionAsync();
                            }
                        }
                        catch (OperationCanceledException) when (_cancellationTokenSource.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception exception)
                        {
                            Serilog.Log.Warning(exception, "Cluster.PostLane 执行异步任务异常: laneIndex={LaneIndex}", _laneIndex);
                        }
                        finally
                        {
                            Interlocked.Decrement(ref _pendingCount);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (_cancellationTokenSource.IsCancellationRequested)
            {
            }
            finally
            {
                CurrentLaneIndexHolder.Value = previousLaneIndex;
            }
        }
    }

    private PostLane[] EnsurePostLanes()
    {
        var existingLanes = _postLanes;
        if (existingLanes is not null)
        {
            return existingLanes;
        }
        lock (_laneInitLock)
        {
            existingLanes = _postLanes;
            if (existingLanes is null)
            {
                existingLanes = new PostLane[PostLaneCount];
                for (var laneIndex = 0; laneIndex < PostLaneCount; laneIndex++)
                {
                    existingLanes[laneIndex] = new PostLane(laneIndex);
                }
                _postLanes = existingLanes;
            }
            return existingLanes;
        }
    }

    private static string ResolveCallerOrigin()
    {
        var currentOrigin = CallOrigin.Current;
        if (string.IsNullOrWhiteSpace(currentOrigin) || currentOrigin == "-")
        {
            return NodeContext.ProcessName;
        }
        return currentOrigin;
    }

    private static int ComputeLaneIndex(string callerOrigin, NodeKind nodeKind, int targetNodeId)
    {
        unchecked
        {
            var hashCode = ((callerOrigin.GetHashCode(StringComparison.Ordinal) * 31 + (int)nodeKind) * 31 + targetNodeId) & int.MaxValue;
            return hashCode % PostLaneCount;
        }
    }

    private void EnqueuePost(NodeKind nodeKind, int targetNodeId, Func<Task> actionAsync)
    {
        var callerOrigin = ResolveCallerOrigin();
        var postLanes = EnsurePostLanes();
        var laneIndex = ComputeLaneIndex(callerOrigin, nodeKind, targetNodeId);
        postLanes[laneIndex].Enqueue(new PostTask(callerOrigin, actionAsync));
    }

    /// <summary>等待当前调用源发往目标节点的所有在途异步 Post 执行完毕，保证 Post -> Call 严格因果有序</summary>
    public Task FlushPostLaneAsync(NodeKind nodeKind, int targetNodeId)
    {
        var postLanes = _postLanes;
        if (postLanes is null)
        {
            return Task.CompletedTask;
        }
        var callerOrigin = ResolveCallerOrigin();
        var laneIndex = ComputeLaneIndex(callerOrigin, nodeKind, targetNodeId);
        return postLanes[laneIndex].FlushBarrierAsync(DefaultTimeout);
    }

    /// <summary>停服排空全部 64 条异步 Post 通道（应在释放 NodeSubscriber gRPC 连接池之前调用）</summary>
    public async Task ShutdownAsync(TimeSpan? drainTimeout = null)
    {
        PostLane[]? activeLanes;
        lock (_laneInitLock)
        {
            activeLanes = _postLanes;
            _postLanes = null;
        }
        if (activeLanes is null)
        {
            return;
        }

        foreach (var postLane in activeLanes)
        {
            postLane.Close();
        }

        var effectiveTimeout = drainTimeout ?? DefaultDrainTimeout;
        var drainStopwatch = Stopwatch.StartNew();
        foreach (var postLane in activeLanes)
        {
            var remainingTimeout = effectiveTimeout - drainStopwatch.Elapsed;
            await postLane.AwaitDrainAsync(remainingTimeout);
        }
    }

    private static CallOptions BuildCallOptions(string? originOverride = null)
    {
        var sourceOrigin = !string.IsNullOrWhiteSpace(originOverride) ? originOverride : ResolveCallerOrigin();
        var metadataHeaders = new Metadata { { RpcServerInterceptor.SourceOriginHeader, sourceOrigin } };
        return new CallOptions(metadataHeaders, deadline: DateTime.UtcNow.Add(DefaultTimeout));
    }

    // ==================== Center RPC ====================

    private static async Task<TResp?> InvokeCenterAsync<TResp>(
        NodeInfo centerNodeInfo,
        Func<CenterRpcService.CenterRpcServiceClient, CallOptions, AsyncUnaryCall<TResp>> rpcInvoker,
        string operationName)
        where TResp : class
    {
        try
        {
            var centerRpcClient = new CenterRpcService.CenterRpcServiceClient(NodeSubscriber.Global.GetCallInvoker(centerNodeInfo));
            return await rpcInvoker(centerRpcClient, BuildCallOptions());
        }
        catch (Exception exception)
        {
            Serilog.Log.Warning(exception, "Cluster.{Operation} 调用 Center({Addr}) 失败", operationName, centerNodeInfo.RpcAddr);
            return null;
        }
    }

    public async Task<TResp?> CallCenterAsync<TResp>(Func<CenterRpcService.CenterRpcServiceClient, CallOptions, AsyncUnaryCall<TResp>> rpcInvoker)
        where TResp : class
    {
        var centerNodeInfo = NacosServiceDiscovery.Global.ChooseSingle(NodeKind.Center);
        if (centerNodeInfo is null)
        {
            Serilog.Log.Warning("Cluster.CallCenterAsync 未发现可用 Center 节点");
            return null;
        }
        await FlushPostLaneAsync(NodeKind.Center, centerNodeInfo.NodeId.Id);
        return await InvokeCenterAsync(centerNodeInfo, rpcInvoker, nameof(CallCenterAsync));
    }

    public void PostCenter<TResp>(Func<CenterRpcService.CenterRpcServiceClient, CallOptions, AsyncUnaryCall<TResp>> rpcInvoker)
        where TResp : class
    {
        var centerNodeInfo = NacosServiceDiscovery.Global.ChooseSingle(NodeKind.Center);
        if (centerNodeInfo is null)
        {
            Serilog.Log.Warning("Cluster.PostCenter 未发现可用 Center 节点");
            return;
        }
        EnqueuePost(NodeKind.Center, centerNodeInfo.NodeId.Id, async () =>
        {
            await InvokeCenterAsync(centerNodeInfo, rpcInvoker, nameof(PostCenter));
        });
    }

    // ==================== Game RPC ====================

    private static async Task<TResp?> InvokeGameAsync<TResp>(
        NodeInfo gameNodeInfo,
        Func<GameRpcService.GameRpcServiceClient, CallOptions, AsyncUnaryCall<TResp>> rpcInvoker,
        string operationName)
        where TResp : class
    {
        try
        {
            var gameRpcClient = new GameRpcService.GameRpcServiceClient(NodeSubscriber.Global.GetCallInvoker(gameNodeInfo));
            return await rpcInvoker(gameRpcClient, BuildCallOptions());
        }
        catch (Exception exception)
        {
            Serilog.Log.Warning(exception, "Cluster.{Operation} 调用 game{Id}({Addr}) 失败", operationName, gameNodeInfo.NodeId.Id, gameNodeInfo.RpcAddr);
            return null;
        }
    }

    public async Task<TResp?> CallGameAsync<TResp>(int gameNodeId, Func<GameRpcService.GameRpcServiceClient, CallOptions, AsyncUnaryCall<TResp>> rpcInvoker)
        where TResp : class
    {
        var gameNodeInfo = NacosServiceDiscovery.Global.GetNode(NodeKind.Game, gameNodeId);
        if (gameNodeInfo is null)
        {
            Serilog.Log.Warning("Cluster.CallGameAsync 未找到目标 Game 节点: gameNodeId={Id}", gameNodeId);
            return null;
        }
        await FlushPostLaneAsync(NodeKind.Game, gameNodeId);
        return await InvokeGameAsync(gameNodeInfo, rpcInvoker, nameof(CallGameAsync));
    }

    public void PostGame<TResp>(int gameNodeId, Func<GameRpcService.GameRpcServiceClient, CallOptions, AsyncUnaryCall<TResp>> rpcInvoker)
        where TResp : class
    {
        var gameNodeInfo = NacosServiceDiscovery.Global.GetNode(NodeKind.Game, gameNodeId);
        if (gameNodeInfo is null)
        {
            Serilog.Log.Warning("Cluster.PostGame 未找到目标 Game 节点: gameNodeId={Id}", gameNodeId);
            return;
        }
        EnqueuePost(NodeKind.Game, gameNodeId, async () =>
        {
            await InvokeGameAsync(gameNodeInfo, rpcInvoker, nameof(PostGame));
        });
    }

    public void PostAllGame<TResp>(Func<GameRpcService.GameRpcServiceClient, CallOptions, AsyncUnaryCall<TResp>> rpcInvoker)
        where TResp : class
    {
        var gameNodeInfos = NacosServiceDiscovery.Global.GetNodes(NodeKind.Game);
        foreach (var gameNodeInfo in gameNodeInfos)
        {
            var targetGameNodeInfo = gameNodeInfo;
            EnqueuePost(NodeKind.Game, targetGameNodeInfo.NodeId.Id, async () =>
            {
                await InvokeGameAsync(targetGameNodeInfo, rpcInvoker, nameof(PostAllGame));
            });
        }
    }

    public void PostAllNormalGame<TResp>(Func<GameRpcService.GameRpcServiceClient, CallOptions, AsyncUnaryCall<TResp>> rpcInvoker)
        where TResp : class
    {
        var normalGameNodes = NacosServiceDiscovery.Global.GetNormalGameNodes();
        foreach (var gameNodeInfo in normalGameNodes)
        {
            var targetGameNodeInfo = gameNodeInfo;
            EnqueuePost(NodeKind.Game, targetGameNodeInfo.NodeId.Id, async () =>
            {
                await InvokeGameAsync(targetGameNodeInfo, rpcInvoker, nameof(PostAllNormalGame));
            });
        }
    }

    public void PostAllCrossGame<TResp>(Func<GameRpcService.GameRpcServiceClient, CallOptions, AsyncUnaryCall<TResp>> rpcInvoker)
        where TResp : class
    {
        var crossGameNodes = NacosServiceDiscovery.Global.GetCrossGameNodes();
        foreach (var gameNodeInfo in crossGameNodes)
        {
            var targetGameNodeInfo = gameNodeInfo;
            EnqueuePost(NodeKind.Game, targetGameNodeInfo.NodeId.Id, async () =>
            {
                await InvokeGameAsync(targetGameNodeInfo, rpcInvoker, nameof(PostAllCrossGame));
            });
        }
    }

    // ==================== Daemon RPC (All Nodes) ====================

    public async Task<List<(NodeInfo Node, TResp? Response, string? Error)>> CallAllDaemonAsync<TResp>(
        Func<DaemonRpcService.DaemonRpcServiceClient, CallOptions, AsyncUnaryCall<TResp>> rpcInvoker)
        where TResp : class
    {
        var allNodeInfos = NacosServiceDiscovery.Global.GetAllNodes();
        var sourceOrigin = ResolveCallerOrigin();

        var daemonTasks = allNodeInfos.Select(async nodeInfo =>
        {
            try
            {
                var daemonRpcClient = new DaemonRpcService.DaemonRpcServiceClient(NodeSubscriber.Global.GetCallInvoker(nodeInfo));
                var rpcResponse = await rpcInvoker(daemonRpcClient, BuildCallOptions(sourceOrigin));
                return (nodeInfo, (TResp?)rpcResponse, (string?)null);
            }
            catch (Exception exception)
            {
                return (nodeInfo, (TResp?)null, (string?)exception.Message);
            }
        });

        return (await Task.WhenAll(daemonTasks)).ToList();
    }
}
