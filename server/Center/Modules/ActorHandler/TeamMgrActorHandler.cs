using Center.Modules.Team;
using Center.Modules.Team.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>TeamMgrActor 邮箱消息绑定器（单一职责：一个组队操作对应一对独立命令）</summary>
public sealed class TeamMgrActorHandler : IActorHandler
{
    [Inject] private TeamService _teamService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<TeamMgrActor, TeamMgrActorId, TeamMgrActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.TeamMgrActor）查询跨服组队大厅列表与当前所在队伍。
        actorGroup.ProtoRequestSpawn<CenterTeamListAsk, CenterTeamListAnswer>((actor, listAsk, _) => _teamService.HandleTeamListAsync(actor, listAsk));

        //功能：（Game.PlayerActor -> Center.TeamMgrActor）创建跨服副本队伍并绑定队长路由。
        actorGroup.ProtoRequestSpawn<CenterTeamCreateAsk, CenterTeamCreateAnswer>((actor, createAsk, _) => _teamService.HandleTeamCreateAsync(actor, createAsk));

        //功能：（Game.PlayerActor -> Center.TeamMgrActor）申请加入目标跨服队伍并广播成员变更。
        actorGroup.ProtoRequestSpawn<CenterTeamJoinAsk, CenterTeamJoinAnswer>((actor, joinAsk, _) => _teamService.HandleTeamJoinAsync(actor, joinAsk));

        //功能：（Game.PlayerActor -> Center.TeamMgrActor）离开当前队伍并在队长退出时自动移交队长。
        actorGroup.ProtoRequestSpawn<CenterTeamLeaveAsk, CenterTeamLeaveAnswer>((actor, leaveAsk, _) => _teamService.HandleTeamLeaveAsync(actor, leaveAsk));

        //功能：（Game.PlayerActor -> Center.TeamMgrActor）执行踢出队员、移交队长、发起或响应组队邀请。
        actorGroup.ProtoRequestSpawn<CenterTeamManageAsk, CenterTeamManageAnswer>((actor, manageAsk, _) => _teamService.HandleTeamManageAsync(actor, manageAsk));
    }
}
