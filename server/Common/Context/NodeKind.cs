namespace Common.Context;

/// <summary>集群四类节点类型枚举（Portal / Game[normal|cross] / Center / Insight）</summary>
public enum NodeKind
{
    Portal,
    Game,
    Center,
    Insight
}

/// <summary>NodeKind 命名与服务名扩展方法</summary>
public static class NodeKindExtensions
{
    public static string ToLowerName(this NodeKind nodeKind)
    {
        return nodeKind switch
        {
            NodeKind.Portal => "portal",
            NodeKind.Game => "game",
            NodeKind.Center => "center",
            NodeKind.Insight => "insight",
            _ => throw new ArgumentOutOfRangeException(nameof(nodeKind), nodeKind, "未知节点类型")
        };
    }

    public static string ServiceName(this NodeKind nodeKind)
    {
        return $"simple-csharp-actor-{nodeKind.ToLowerName()}";
    }

    public static bool TryParseNodeKind(string? rawNodeKind, out NodeKind nodeKind)
    {
        if (string.IsNullOrWhiteSpace(rawNodeKind))
        {
            nodeKind = default;
            return false;
        }
        switch (rawNodeKind.Trim().ToLowerInvariant())
        {
            case "portal":
                nodeKind = NodeKind.Portal;
                return true;
            case "game":
                nodeKind = NodeKind.Game;
                return true;
            case "center":
                nodeKind = NodeKind.Center;
                return true;
            case "insight":
                nodeKind = NodeKind.Insight;
                return true;
            default:
                nodeKind = default;
                return false;
        }
    }

    public static readonly NodeKind[] AllKinds =
    [
        NodeKind.Portal,
        NodeKind.Game,
        NodeKind.Center,
        NodeKind.Insight
    ];
}
