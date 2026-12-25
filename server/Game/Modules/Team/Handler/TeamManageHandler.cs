using Common.Di;
using Game.ClientMessage;
using Game.Modules.Team;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Team.Handler;

/// <summary>队伍管理操作处理器</summary>
public sealed class TeamManageHandler : IPlayerRequestHandler<TeamManageReq>
{
    [Inject] private TeamClientService _teamClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, TeamManageReq teamManageReq)
    {
        return _teamClientService.HandleTeamManageAsync(playerActor, teamManageReq);
    }
}