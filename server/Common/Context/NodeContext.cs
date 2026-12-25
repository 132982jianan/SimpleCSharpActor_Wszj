namespace Common.Context;

/// <summary>当前进程节点上下文（在启动第 1 步初始化身份，第 4 步初始化完整 NodeInfo）</summary>
public static class NodeContext
{
    private static NodeKind _kind = NodeKind.Game;
    private static NodeId _nodeId = new(1);
    private static GameServerType _serverType = GameServerType.Normal;
    private static string _processName = "game1";
    private static long _startInstant = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private static NodeInfo? _selfNodeInfo;

    public static NodeKind Kind
    {
        get
        {
            return _kind;
        }
    }

    public static NodeId NodeId
    {
        get
        {
            return _nodeId;
        }
    }

    public static GameServerType ServerType
    {
        get
        {
            return _serverType;
        }
    }

    public static bool IsCrossGame
    {
        get
        {
            return _kind == NodeKind.Game && _serverType == GameServerType.Cross;
        }
    }

    public static string ProcessName
    {
        get
        {
            return _processName;
        }
    }

    public static long StartInstant
    {
        get
        {
            return _startInstant;
        }
    }

    public static NodeInfo SelfNodeInfo
    {
        get
        {
            return _selfNodeInfo ?? throw new InvalidOperationException("NodeContext.SelfNodeInfo 尚未初始化");
        }
    }

    public static NodeInfo? TrySelfNodeInfo
    {
        get
        {
            return _selfNodeInfo;
        }
    }

    public static void InitIdentity(NodeKind nodeKind, NodeId nodeId, GameServerType serverType = GameServerType.Normal)
    {
        _kind = nodeKind;
        _nodeId = nodeId;
        _serverType = nodeKind == NodeKind.Game ? serverType : GameServerType.Normal;
        if (nodeKind == NodeKind.Game && _serverType == GameServerType.Cross)
        {
            var crossIndex = nodeId.Id > 100 ? nodeId.Id - 100 : nodeId.Id;
            _processName = $"cross{crossIndex}";
        }
        else
        {
            _processName = $"{nodeKind.ToLowerName()}{nodeId.Id}";
        }
        _startInstant = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _selfNodeInfo = null;
    }

    public static void InitNodeInfo(NodeInfo nodeInfo)
    {
        _selfNodeInfo = nodeInfo;
    }
}
