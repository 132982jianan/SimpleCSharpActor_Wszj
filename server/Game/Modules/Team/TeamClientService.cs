using Common.Di;
using Common.Service;
using Game.Modules.Player.Actor;
using Game.Modules.Team.Manager;
using Proto;

namespace Game.Modules.Team;

/*
 功能：Game 侧跨服组队对外唯一服务入口，统一将玩家组队请求委托至 TeamClientManager 编排。
 */
public sealed class TeamClientService : IService
{
    [Inject] private TeamClientManager _teamClientManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.TeamMgrActor）查询跨服组队大厅队伍列表。
     */
    public Task HandleTeamListAsync(PlayerActor playerActor, TeamListReq req)
    {
        return _teamClientManager.HandleTeamListAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.TeamMgrActor）创建跨服队伍并缓存本地队伍 ID。
     */
    public Task HandleTeamCreateAsync(PlayerActor playerActor, TeamCreateReq req)
    {
        return _teamClientManager.HandleTeamCreateAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.TeamMgrActor）加入指定跨服队伍并缓存本地队伍 ID。
     */
    public Task HandleTeamJoinAsync(PlayerActor playerActor, TeamJoinReq req)
    {
        return _teamClientManager.HandleTeamJoinAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.TeamMgrActor）离开当前跨服队伍并清空本地队伍 ID。
     */
    public Task HandleTeamLeaveAsync(PlayerActor playerActor, TeamLeaveReq req)
    {
        return _teamClientManager.HandleTeamLeaveAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.TeamMgrActor）执行队伍邀请、踢人、移交队长等管理操作。
     */
    public Task HandleTeamManageAsync(PlayerActor playerActor, TeamManageReq req)
    {
        return _teamClientManager.HandleTeamManageAsync(playerActor, req);
    }
}
