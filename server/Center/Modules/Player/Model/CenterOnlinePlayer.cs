namespace Center.Modules.Player.Model;

/// <summary>Center 维护的全服在线玩家路由快照（区分归属 SectorId 与当前所在 CurrentNodeId）</summary>
public sealed class CenterOnlinePlayer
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
}
