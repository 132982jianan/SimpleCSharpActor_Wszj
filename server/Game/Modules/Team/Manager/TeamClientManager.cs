using Common.Di;
using Common.Rpc;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;
using Rpc;

namespace Game.Modules.Team.Manager;

/*
 功能：Game 侧跨服组队管理器，统一调用 Center.TeamMgrActor 独立命令并在 PlayerActor 状态中维护本地 TeamId 缓存。
 */
public sealed class TeamClientManager
{
    [Inject] private PlayerService _playerService = null!;
    [Inject] private Cluster _cluster = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.TeamMgrActor）调用 Center 组队管理器查询当前队伍列表并下发客户端。
     */
    public async Task HandleTeamListAsync(PlayerActor playerActor, TeamListReq req)
    {
        // 1. 向 Center.TeamMgrActor 发起队伍列表查询 RPC
        var state = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.TeamListAsync(new CenterTeamListAsk
            {
                RoleId = state.DbRole.RoleId,
                Req = req
            }, callOptions));

        // 2. 下发队伍列表或降级错误码给玩家
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new TeamListResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.TeamMgrActor）调用 Center 创建跨服队伍，成功时缓存本地 TeamId 并推送响应。
     */
    public async Task HandleTeamCreateAsync(PlayerActor playerActor, TeamCreateReq req)
    {
        // 1. 向 Center.TeamMgrActor 发起创建队伍请求
        var state = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.TeamCreateAsync(new CenterTeamCreateAsk
            {
                RoleId = state.DbRole.RoleId,
                Req = req
            }, callOptions));

        // 2. 成功时同步缓存玩家本地 TeamId 并下发回包；失败时返回错误码
        if (answer is { Ok: true, Resp: not null })
        {
            state.TeamId = answer.TeamId;
            _playerService.PushToPlayer(state, answer.Resp);
        }
        else
        {
            _playerService.PushToPlayer(state, new TeamCreateResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
        }
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.TeamMgrActor）调用 Center 加入指定跨服队伍，成功时缓存本地 TeamId 并推送响应。
     */
    public async Task HandleTeamJoinAsync(PlayerActor playerActor, TeamJoinReq req)
    {
        // 1. 向 Center.TeamMgrActor 发起入队请求
        var state = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.TeamJoinAsync(new CenterTeamJoinAsk
            {
                RoleId = state.DbRole.RoleId,
                Req = req
            }, callOptions));

        // 2. 成功时缓存本地 TeamId 并下发回包；失败时返回错误码
        if (answer is { Ok: true, Resp: not null })
        {
            state.TeamId = answer.TeamId;
            _playerService.PushToPlayer(state, answer.Resp);
        }
        else
        {
            _playerService.PushToPlayer(state, new TeamJoinResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
        }
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.TeamMgrActor）调用 Center 退出当前跨服队伍，成功时清空本地 TeamId 并推送响应。
     */
    public async Task HandleTeamLeaveAsync(PlayerActor playerActor, TeamLeaveReq req)
    {
        // 1. 向 Center.TeamMgrActor 发起退队请求
        var state = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.TeamLeaveAsync(new CenterTeamLeaveAsk
            {
                RoleId = state.DbRole.RoleId,
                Req = req
            }, callOptions));

        // 2. 成功时清空本地 TeamId 缓存并下发退队回执；失败时返回错误码
        if (answer is { Ok: true })
        {
            state.TeamId = 0L;
            _playerService.PushToPlayer(state, answer.Resp ?? new TeamLeaveResp { Code = ErrorCode.ErrOk });
        }
        else
        {
            _playerService.PushToPlayer(state, new TeamLeaveResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
        }
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.TeamMgrActor）转发队伍管理操作至 Center，若涉及接受邀请入队则同步更新本地 TeamId。
     */
    public async Task HandleTeamManageAsync(PlayerActor playerActor, TeamManageReq req)
    {
        // 1. 携带角色名称向 Center.TeamMgrActor 发起队伍管理 RPC
        var state = playerActor.MustState();
        var role = state.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.TeamManageAsync(new CenterTeamManageAsk
            {
                RoleId = role.RoleId,
                RoleName = role.Name,
                Req = req
            }, callOptions));

        // 2. 成功时若返回了新加入队伍 ID 则更新本地缓存，随后下发回包
        if (answer is { Ok: true, Resp: not null })
        {
            if (answer.JoinedTeamId > 0L)
            {
                state.TeamId = answer.JoinedTeamId;
            }
            _playerService.PushToPlayer(state, answer.Resp);
        }
        else
        {
            _playerService.PushToPlayer(state, new TeamManageResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
        }
    }
}
