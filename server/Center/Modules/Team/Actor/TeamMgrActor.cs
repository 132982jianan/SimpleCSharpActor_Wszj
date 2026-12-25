using Common.Actor;

namespace Center.Modules.Team.Actor;

/// <summary>跨服组队管理 Actor</summary>
public sealed class TeamMgrActor : Actor<TeamMgrActorId, TeamMgrActorState>
{
    public TeamMgrActor(TeamMgrActorId actorId, TeamMgrActorState? actorState) : base(actorId, actorState)
    {
    }
}
