using Center.Modules.Team.Actor;
using Center.Modules.Team.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Team;

/*
功能：Center 跨服组队对外唯一服务入口，负责向 TeamMgrActor 投递组队消息及承接邮箱回调。
*/
public sealed class TeamService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private TeamManager _teamManager = null!;

    /*
    功能：（CenterRpcImpl -> Center.TeamMgrActor）向 TeamMgrActor 发起查询跨服组队列表 CallProtoAsync 请求。
    */
    public async Task<CenterTeamListAnswer> TeamListAsync(CenterTeamListAsk listAsk)
    {
        // 1. 投递组队列表查询请求至 TeamMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<TeamMgrActorId, TeamMgrActorState, CenterTeamListAsk, CenterTeamListAnswer>(
            TeamMgrActorId.Instance, listAsk);

        // 2. 兜底返回服务繁忙应答或查询结果
        return answer ?? new CenterTeamListAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "组队服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.TeamMgrActor）向 TeamMgrActor 发起创建跨服队伍 CallProtoAsync 请求。
    */
    public async Task<CenterTeamCreateAnswer> TeamCreateAsync(CenterTeamCreateAsk createAsk)
    {
        // 1. 投递创建跨服队伍请求至 TeamMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<TeamMgrActorId, TeamMgrActorState, CenterTeamCreateAsk, CenterTeamCreateAnswer>(
            TeamMgrActorId.Instance, createAsk);

        // 2. 兜底返回服务繁忙应答或建队结果
        return answer ?? new CenterTeamCreateAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "组队服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.TeamMgrActor）向 TeamMgrActor 发起加入跨服队伍 CallProtoAsync 请求。
    */
    public async Task<CenterTeamJoinAnswer> TeamJoinAsync(CenterTeamJoinAsk joinAsk)
    {
        // 1. 投递加入跨服队伍请求至 TeamMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<TeamMgrActorId, TeamMgrActorState, CenterTeamJoinAsk, CenterTeamJoinAnswer>(
            TeamMgrActorId.Instance, joinAsk);

        // 2. 兜底返回服务繁忙应答或入队结果
        return answer ?? new CenterTeamJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "组队服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.TeamMgrActor）向 TeamMgrActor 发起离开当前跨服队伍 CallProtoAsync 请求。
    */
    public async Task<CenterTeamLeaveAnswer> TeamLeaveAsync(CenterTeamLeaveAsk leaveAsk)
    {
        // 1. 投递离队请求至 TeamMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<TeamMgrActorId, TeamMgrActorState, CenterTeamLeaveAsk, CenterTeamLeaveAnswer>(
            TeamMgrActorId.Instance, leaveAsk);

        // 2. 兜底返回服务繁忙应答或离队结果
        return answer ?? new CenterTeamLeaveAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "组队服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.TeamMgrActor）向 TeamMgrActor 发起跨服队伍管理操作 CallProtoAsync 请求。
    */
    public async Task<CenterTeamManageAnswer> TeamManageAsync(CenterTeamManageAsk manageAsk)
    {
        // 1. 投递队伍管理请求至 TeamMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<TeamMgrActorId, TeamMgrActorState, CenterTeamManageAsk, CenterTeamManageAnswer>(
            TeamMgrActorId.Instance, manageAsk);

        // 2. 兜底返回服务繁忙应答或管理结果
        return answer ?? new CenterTeamManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "组队服务繁忙" };
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）受理跨服组队列表查询消息，委托 TeamManager 读取本人队伍与可加入队伍列表。
    */
    public Task<CenterTeamListAnswer> HandleTeamListAsync(TeamMgrActor actor, CenterTeamListAsk listAsk)
    {
        return _teamManager.HandleTeamListAsync(actor, listAsk);
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）受理创建跨服队伍消息，委托 TeamManager 执行串行建队。
    */
    public Task<CenterTeamCreateAnswer> HandleTeamCreateAsync(TeamMgrActor actor, CenterTeamCreateAsk createAsk)
    {
        return _teamManager.HandleTeamCreateAsync(actor, createAsk);
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）受理加入跨服队伍消息，委托 TeamManager 执行串行入队与广播。
    */
    public Task<CenterTeamJoinAnswer> HandleTeamJoinAsync(TeamMgrActor actor, CenterTeamJoinAsk joinAsk)
    {
        return _teamManager.HandleTeamJoinAsync(actor, joinAsk);
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）受理离队消息，委托 TeamManager 执行成员移出、解散或队长顺延。
    */
    public Task<CenterTeamLeaveAnswer> HandleTeamLeaveAsync(TeamMgrActor actor, CenterTeamLeaveAsk leaveAsk)
    {
        return _teamManager.HandleTeamLeaveAsync(actor, leaveAsk);
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）受理队伍管理消息，委托 TeamManager 执行踢人、转让队长与邀请应答。
    */
    public Task<CenterTeamManageAnswer> HandleTeamManageAsync(TeamMgrActor actor, CenterTeamManageAsk manageAsk)
    {
        return _teamManager.HandleTeamManageAsync(actor, manageAsk);
    }
}
