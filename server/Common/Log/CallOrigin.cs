using Common.Context;

namespace Common.Log;

/// <summary>基于 AsyncLocal 的全链路调用源透传与当前运行 Actor 标识（对标 Kotlin CallOrigin / Rust task_local）</summary>
public static class CallOrigin
{
    private sealed record CallOriginSnapshot(string Origin, string? RpcServicePrefix);

    private static readonly AsyncLocal<CallOriginSnapshot?> OriginHolder = new();
    private static readonly AsyncLocal<(Type GroupType, object ActorId)?> CurrentActorHolder = new();

    public static string Current
    {
        get
        {
            return OriginHolder.Value?.Origin ?? "-";
        }
    }

    public static string? CurrentRpcServicePrefix
    {
        get
        {
            return OriginHolder.Value?.RpcServicePrefix;
        }
    }

    public static (Type GroupType, object ActorId)? CurrentActor
    {
        get
        {
            return CurrentActorHolder.Value;
        }
    }

    public static string CurrentOrNodeName()
    {
        var existingOrigin = OriginHolder.Value?.Origin;
        if (!string.IsNullOrWhiteSpace(existingOrigin) && existingOrigin != "-")
        {
            return existingOrigin;
        }
        return string.IsNullOrWhiteSpace(NodeContext.ProcessName) ? "-" : NodeContext.ProcessName;
    }

    public static IDisposable Scope(string callOrigin, string? rpcServicePrefix = null)
    {
        var previousSnapshot = OriginHolder.Value;
        OriginHolder.Value = new CallOriginSnapshot(callOrigin, rpcServicePrefix);
        return new RestoreScope(() =>
        {
            OriginHolder.Value = previousSnapshot;
        });
    }

    public static IDisposable ScopeActor(string callOrigin, Type actorGroupType, object actorId)
    {
        var previousSnapshot = OriginHolder.Value;
        var previousActor = CurrentActorHolder.Value;
        OriginHolder.Value = new CallOriginSnapshot(callOrigin, null);
        CurrentActorHolder.Value = (actorGroupType, actorId);
        return new RestoreScope(() =>
        {
            OriginHolder.Value = previousSnapshot;
            CurrentActorHolder.Value = previousActor;
        });
    }

    private sealed class RestoreScope : IDisposable
    {
        private readonly Action _restoreAction;
        private bool _disposed;

        public RestoreScope(Action restoreAction)
        {
            _restoreAction = restoreAction;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _restoreAction();
        }
    }
}
