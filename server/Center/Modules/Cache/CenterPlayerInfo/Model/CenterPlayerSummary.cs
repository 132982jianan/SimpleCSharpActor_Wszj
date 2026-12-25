namespace Center.Modules.Cache.CenterPlayerInfo.Model;

/// <summary>Center 统一玩家路由与摘要缓存模型（在线与离线角色均缓存于 ConcurrentDictionary，通过 Online 区分在线状态）</summary>
public sealed class CenterPlayerSummary
{
    public string AccountId { get; set; } = string.Empty;
    public long RoleId { get; set; }
    public int SectorId { get; set; }
    public int CurrentNodeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Profession { get; set; }
    public int Level { get; set; } = 1;
    public long CombatPower { get; set; }
    public int MapId { get; set; }
    public int LineId { get; set; }
    public long GuildId { get; set; }
    public long TeamId { get; set; }
    public bool Online { get; set; }
}
