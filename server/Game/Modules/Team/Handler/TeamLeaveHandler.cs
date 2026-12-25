using Common.Di;
using Game.ClientMessage;
using Game.Modules.Team;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Team.Handler;

/// <summary>离开队伍处理器</summary>
public sealed class TeamLeaveHandler : IPlayerRequestHandler<TeamLeaveReq>
{
    [Inject] private TeamClientService _teamClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, TeamLeaveReq teamLeaveReq)
    {
        return _teamClientService.HandleTeamLeaveAsync(playerActor, teamLeaveReq);
    }
}