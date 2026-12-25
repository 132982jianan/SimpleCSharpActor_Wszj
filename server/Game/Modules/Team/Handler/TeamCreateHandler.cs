using Common.Di;
using Game.ClientMessage;
using Game.Modules.Team;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Team.Handler;

/// <summary>创建跨服队伍处理器</summary>
public sealed class TeamCreateHandler : IPlayerRequestHandler<TeamCreateReq>
{
    [Inject] private TeamClientService _teamClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, TeamCreateReq teamCreateReq)
    {
        return _teamClientService.HandleTeamCreateAsync(playerActor, teamCreateReq);
    }
}