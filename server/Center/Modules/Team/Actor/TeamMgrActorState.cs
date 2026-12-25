using Common.Actor;

namespace Center.Modules.Team.Actor;

/// <summary>跨服组队运行期内存状态</summary>
public sealed class TeamMgrActorState : IActorState
{
    public Dictionary<long, TeamRecord> Teams { get; } = new();
    public Dictionary<long, long> RoleTeamMap { get; } = new();
}

/// <summary>单支跨服队伍数据结构</summary>
public sealed class TeamRecord
{
    public long TeamId { get; set; }
    public int TargetDungeonId { get; set; }
    public int MaxMembers { get; set; } = 4;
    public long LeaderRoleId { get; set; }
    public List<long> MemberRoleIds { get; } = new();
}
