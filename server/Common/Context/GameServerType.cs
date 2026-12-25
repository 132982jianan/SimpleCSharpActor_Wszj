namespace Common.Context;

/// <summary>Game 节点角色类型（normal 本服区服 / cross 跨服公共图与副本服）</summary>
public enum GameServerType
{
    Normal,
    Cross
}

public static class GameServerTypeExtensions
{
    public static string ToLowerName(this GameServerType serverType)
    {
        return serverType switch
        {
            GameServerType.Normal => "normal",
            GameServerType.Cross => "cross",
            _ => throw new ArgumentOutOfRangeException(nameof(serverType), serverType, null)
        };
    }

    public static bool TryParseServerType(string? rawValue, out GameServerType serverType)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            serverType = GameServerType.Normal;
            return false;
        }
        switch (rawValue.Trim().ToLowerInvariant())
        {
            case "normal":
                serverType = GameServerType.Normal;
                return true;
            case "cross":
                serverType = GameServerType.Cross;
                return true;
            default:
                serverType = GameServerType.Normal;
                return false;
        }
    }
}
