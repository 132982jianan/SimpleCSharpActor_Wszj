using Common.Di;
using Game.ClientMessage;
using Game.Modules.Team;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Team.Handler;

/// <summary>队伍大厅查询处理器</summary>
public sealed class TeamListHandler : IPlayerRequestHandler<TeamListReq>
{
    [Inject] private TeamClientService _teamClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, TeamListReq teamListReq)
    {
        return _teamClientService.HandleTeamListAsync(playerActor, teamListReq);
    }
}