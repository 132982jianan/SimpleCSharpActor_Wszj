using Common.Context;

namespace Common.Rpc;

/// <summary>节点间 gRPC 全链路日志元数据键与端点/方法名格式化辅助（对标 SimpleKtActor RpcLogHeaders.kt）</summary>
public static class RpcLogHeaders
{
    public const string SourceOriginHeader = "x-source-origin";

    public static bool IsIgnoredMethod(string fullMethodName)
    {
        var normalizedName = fullMethodName.TrimStart('/');
        return normalizedName.StartsWith("grpc.health.", StringComparison.Ordinal)
            || normalizedName.StartsWith("grpc.reflection.", StringComparison.Ordinal);
    }

    public static string FormatMethodName(string fullMethodName)
    {
        var normalizedName = fullMethodName.TrimStart('/');
        if (normalizedName.StartsWith("rpc.", StringComparison.Ordinal))
        {
            return normalizedName[4..];
        }
        return normalizedName;
    }

    public static string? ExtractServicePrefix(string fullMethodName)
    {
        var shortMethodName = FormatMethodName(fullMethodName);
        var slashIndex = shortMethodName.IndexOf('/');
        var serviceName = slashIndex >= 0 ? shortMethodName[..slashIndex] : shortMethodName;
        if (serviceName.EndsWith("RpcService", StringComparison.Ordinal))
        {
            return serviceName[..^"RpcService".Length];
        }
        return null;
    }

    public static string FormatEndpoint(string nodeName, string shortMethodName)
    {
        if (string.IsNullOrWhiteSpace(nodeName) || nodeName == "-")
        {
            return shortMethodName;
        }
        return $"{nodeName}.{shortMethodName}";
    }

    public static string CurrentNodeName()
    {
        return string.IsNullOrWhiteSpace(NodeContext.ProcessName) ? "-" : NodeContext.ProcessName;
    }
}
