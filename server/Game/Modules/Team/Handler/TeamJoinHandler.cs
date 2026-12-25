using Common.Di;
using Game.ClientMessage;
using Game.Modules.Team;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Team.Handler;

/// <summary>加入队伍处理器</summary>
public sealed class TeamJoinHandler : IPlayerRequestHandler<TeamJoinReq>
{
    [Inject] private TeamClientService _teamClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, TeamJoinReq teamJoinReq)
    {
        return _teamClientService.HandleTeamJoinAsync(playerActor, teamJoinReq);
    }
}