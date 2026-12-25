using Center.Modules.Cache.CenterPlayerInfo;
using Center.Modules.Cache.CenterPlayerInfo.Model;
using Center.Modules.Team.Actor;
using Common.Di;
using Common.Modules.Id;
using Proto;
using Rpc;

namespace Center.Modules.Team.Manager;

/*
功能：Center 跨服组队全生命周期管理器（运行于 TeamMgrActor 邮箱上下文，成员摘要在线走并发字典、离线走 RoleCacheActor 并发加载）。
*/
public sealed class TeamManager
{
    [Inject] private IdService _idService = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;

    /*
    功能：（Center.TeamMgrActor 邮箱内）获取或初始化跨服组队状态。
    */
    private static TeamMgrActorState EnsureTeamState(TeamMgrActor teamMgrActor)
    {
        if (teamMgrActor.State is { } existingState)
        {
            return existingState;
        }

        var teamState = new TeamMgrActorState();
        teamMgrActor.SetState(teamState);
        return teamState;
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）查询请求者当前所在队伍，并按目标副本过滤返回未满员的跨服队伍列表。
    */
    public async Task<CenterTeamListAnswer> HandleTeamListAsync(TeamMgrActor actor, CenterTeamListAsk listAsk)
    {
        // 1. 获取 TeamMgrActor 状态并收集涉及队伍与成员 ID
        var state = EnsureTeamState(actor);
        var request = listAsk.Req ?? new TeamListReq();
        var response = new TeamListResp { Code = ErrorCode.ErrOk };

        TeamRecord? myTeam = null;
        if (state.RoleTeamMap.TryGetValue(listAsk.RoleId, out var myTeamId))
        {
            state.Teams.TryGetValue(myTeamId, out myTeam);
        }

        var visibleTeams = new List<TeamRecord>();
        foreach (var teamRecord in state.Teams.Values)
        {
            if (request.TargetDungeonId > 0 && teamRecord.TargetDungeonId != request.TargetDungeonId)
            {
                continue;
            }
            if (teamRecord.MemberRoleIds.Count < teamRecord.MaxMembers)
            {
                visibleTeams.Add(teamRecord);
            }
        }

        var allMemberIds = new HashSet<long>();
        if (myTeam is not null)
        {
            foreach (var memberRoleId in myTeam.MemberRoleIds)
            {
                allMemberIds.Add(memberRoleId);
            }
        }
        foreach (var teamRecord in visibleTeams)
        {
            foreach (var memberRoleId in teamRecord.MemberRoleIds)
            {
                allMemberIds.Add(memberRoleId);
            }
        }

        // 2. 并发拉取所有涉及成员摘要（在线走并发字典，离线走 RoleCacheActor 并发加载）
        var summaryMap = await _playerMgrService.GetPlayerInfosAsync(allMemberIds);
        if (myTeam is not null)
        {
            response.MyTeam = BuildTeamInfo(myTeam, summaryMap);
        }
        foreach (var teamRecord in visibleTeams)
        {
            response.Teams.Add(BuildTeamInfo(teamRecord, summaryMap));
        }

        return new CenterTeamListAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = response };
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）校验角色未入队、分配全局队伍 ID、登记队内映射并同步更新 CenterPlayerMgr 队伍绑定。
    */
    public async Task<CenterTeamCreateAnswer> HandleTeamCreateAsync(TeamMgrActor actor, CenterTeamCreateAsk createAsk)
    {
        // 1. 获取 TeamMgrActor 状态并校验创建者当前未在任何队伍中
        var state = EnsureTeamState(actor);
        if (state.RoleTeamMap.ContainsKey(createAsk.RoleId))
        {
            return new CenterTeamCreateAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamAlreadyInTeam, Message = "您已在队伍中" };
        }

        // 2. 申请全局唯一队伍 ID 并初始化队伍记录与队长成员
        var request = createAsk.Req ?? new TeamCreateReq();
        var teamId = await _idService.NextTeamIdAsync();
        var teamRecord = new TeamRecord
        {
            TeamId = teamId,
            TargetDungeonId = request.TargetDungeonId,
            LeaderRoleId = createAsk.RoleId
        };
        teamRecord.MemberRoleIds.Add(createAsk.RoleId);

        // 3. 写入 Actor 状态表、同步在线路由队伍绑定并返回队伍详情
        state.Teams[teamId] = teamRecord;
        state.RoleTeamMap[createAsk.RoleId] = teamId;
        _playerMgrService.UpdateTeamBinding(createAsk.RoleId, teamId);
        var summaryMap = await _playerMgrService.GetPlayerInfosAsync(teamRecord.MemberRoleIds);

        return new CenterTeamCreateAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            TeamId = teamId,
            Resp = new TeamCreateResp { Code = ErrorCode.ErrOk, Team = BuildTeamInfo(teamRecord, summaryMap) }
        };
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）校验未入队、目标队伍存在与未满员后加入成员，更新路由绑定并广播队伍变更。
    */
    public async Task<CenterTeamJoinAnswer> HandleTeamJoinAsync(TeamMgrActor actor, CenterTeamJoinAsk joinAsk)
    {
        // 1. 获取 TeamMgrActor 状态，校验申请者未入队、目标队伍存在且人数未满
        var state = EnsureTeamState(actor);
        if (state.RoleTeamMap.ContainsKey(joinAsk.RoleId))
        {
            return new CenterTeamJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamAlreadyInTeam, Message = "您已在队伍中" };
        }
        var request = joinAsk.Req ?? new TeamJoinReq();
        if (!state.Teams.TryGetValue(request.TeamId, out var teamRecord))
        {
            return new CenterTeamJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamNotFound, Message = "目标队伍不存在" };
        }
        if (teamRecord.MemberRoleIds.Count >= teamRecord.MaxMembers)
        {
            return new CenterTeamJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamFull, Message = "目标队伍已满" };
        }

        // 2. 将成员加入队伍、更新 Actor 映射与 CenterPlayerMgr 队伍绑定并全队广播
        teamRecord.MemberRoleIds.Add(joinAsk.RoleId);
        state.RoleTeamMap[joinAsk.RoleId] = teamRecord.TeamId;
        _playerMgrService.UpdateTeamBinding(joinAsk.RoleId, teamRecord.TeamId);
        var summaryMap = await _playerMgrService.GetPlayerInfosAsync(teamRecord.MemberRoleIds);
        BroadcastTeamUpdate(teamRecord, summaryMap);

        // 3. 返回入队成功应答
        return new CenterTeamJoinAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            TeamId = teamRecord.TeamId,
            Resp = new TeamJoinResp { Code = ErrorCode.ErrOk, Team = BuildTeamInfo(teamRecord, summaryMap) }
        };
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）移出离队成员并清除在线绑定；空队自动销毁，队长离队则自动移交首位剩余队员并广播更新。
    */
    public async Task<CenterTeamLeaveAnswer> HandleTeamLeaveAsync(TeamMgrActor actor, CenterTeamLeaveAsk leaveAsk)
    {
        // 1. 获取 TeamMgrActor 状态并校验角色当前在队中
        var state = EnsureTeamState(actor);
        if (!state.RoleTeamMap.TryGetValue(leaveAsk.RoleId, out var teamId)
            || !state.Teams.TryGetValue(teamId, out var teamRecord))
        {
            return new CenterTeamLeaveAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamNotInTeam, Message = "您当前不在队伍中" };
        }

        // 2. 将角色移出成员列表并清理 Actor 反向索引与在线队伍绑定
        teamRecord.MemberRoleIds.Remove(leaveAsk.RoleId);
        state.RoleTeamMap.Remove(leaveAsk.RoleId);
        _playerMgrService.UpdateTeamBinding(leaveAsk.RoleId, 0L);

        // 3. 若队伍已空则销毁队伍；否则在队长离队时顺延新队长并广播队伍变更
        if (teamRecord.MemberRoleIds.Count == 0)
        {
            state.Teams.Remove(teamId);
        }
        else
        {
            if (teamRecord.LeaderRoleId == leaveAsk.RoleId)
            {
                teamRecord.LeaderRoleId = teamRecord.MemberRoleIds[0];
            }
            var summaryMap = await _playerMgrService.GetPlayerInfosAsync(teamRecord.MemberRoleIds);
            BroadcastTeamUpdate(teamRecord, summaryMap);
        }

        // 4. 返回离队成功应答
        return new CenterTeamLeaveAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new TeamLeaveResp { Code = ErrorCode.ErrOk }
        };
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）受理受邀者同意/拒绝入队，以及队长的踢人、转让队长和发送组队邀请操作。
    */
    public async Task<CenterTeamManageAnswer> HandleTeamManageAsync(TeamMgrActor actor, CenterTeamManageAsk manageAsk)
    {
        // 1. 获取 TeamMgrActor 状态，优先处理无需队长身份的受邀应答（4=同意入队、5=拒绝邀请）
        var state = EnsureTeamState(actor);
        var request = manageAsk.Req ?? new TeamManageReq();
        if (request.ActionType == 4)
        {
            if (state.RoleTeamMap.ContainsKey(manageAsk.RoleId))
            {
                return new CenterTeamManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamAlreadyInTeam, Message = "您已在队伍中" };
            }
            if (!state.Teams.TryGetValue(request.InviteTeamId, out var invitedTeam))
            {
                return new CenterTeamManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamNotFound, Message = "邀请队伍已解散" };
            }
            if (invitedTeam.MemberRoleIds.Count >= invitedTeam.MaxMembers)
            {
                return new CenterTeamManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamFull, Message = "邀请队伍已满" };
            }
            invitedTeam.MemberRoleIds.Add(manageAsk.RoleId);
            state.RoleTeamMap[manageAsk.RoleId] = invitedTeam.TeamId;
            _playerMgrService.UpdateTeamBinding(manageAsk.RoleId, invitedTeam.TeamId);
            var invitedSummaryMap = await _playerMgrService.GetPlayerInfosAsync(invitedTeam.MemberRoleIds);
            BroadcastTeamUpdate(invitedTeam, invitedSummaryMap);
            return new CenterTeamManageAnswer
            {
                Ok = true,
                ErrorCode = (int)ErrorCode.ErrOk,
                JoinedTeamId = invitedTeam.TeamId,
                Resp = new TeamManageResp { Code = ErrorCode.ErrOk, Team = BuildTeamInfo(invitedTeam, invitedSummaryMap) }
            };
        }
        if (request.ActionType == 5)
        {
            return new CenterTeamManageAnswer
            {
                Ok = true,
                ErrorCode = (int)ErrorCode.ErrOk,
                Resp = new TeamManageResp { Code = ErrorCode.ErrOk }
            };
        }

        // 2. 校验操作者当前在队中且具备队长权限
        if (!state.RoleTeamMap.TryGetValue(manageAsk.RoleId, out var teamId)
            || !state.Teams.TryGetValue(teamId, out var teamRecord))
        {
            return new CenterTeamManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamNotInTeam, Message = "当前不在队伍中" };
        }
        if (teamRecord.LeaderRoleId != manageAsk.RoleId)
        {
            return new CenterTeamManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamNoPermission, Message = "仅队长可执行该操作" };
        }

        // 3. 按管理类型分派执行：1=踢出队员、2=移交队长、3=定向发送组队邀请
        switch (request.ActionType)
        {
            case 1:
                if (request.TargetRoleId == manageAsk.RoleId || !teamRecord.MemberRoleIds.Remove(request.TargetRoleId))
                {
                    return new CenterTeamManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.RoleNotFound, Message = "目标不在队伍中" };
                }
                state.RoleTeamMap.Remove(request.TargetRoleId);
                _playerMgrService.UpdateTeamBinding(request.TargetRoleId, 0L);
                _playerMgrService.PushToRole(request.TargetRoleId, new TeamUpdatePush());
                break;
            case 2:
                if (!teamRecord.MemberRoleIds.Contains(request.TargetRoleId))
                {
                    return new CenterTeamManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.RoleNotFound, Message = "目标不在队伍中" };
                }
                teamRecord.LeaderRoleId = request.TargetRoleId;
                break;
            case 3:
                _playerMgrService.PushToRole(request.TargetRoleId, new TeamInvitePush
                {
                    TeamId = teamRecord.TeamId,
                    InviterRoleId = manageAsk.RoleId,
                    InviterName = manageAsk.RoleName,
                    TargetDungeonId = teamRecord.TargetDungeonId
                });
                break;
            default:
                return new CenterTeamManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "未知队伍管理操作" };
        }

        // 4. 并发拉取队员摘要，按需广播变更并返回最新队伍信息
        var summaryMap = await _playerMgrService.GetPlayerInfosAsync(teamRecord.MemberRoleIds);
        if (request.ActionType is 1 or 2)
        {
            BroadcastTeamUpdate(teamRecord, summaryMap);
        }

        return new CenterTeamManageAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new TeamManageResp { Code = ErrorCode.ErrOk, Team = BuildTeamInfo(teamRecord, summaryMap) }
        };
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内）基于 RoleCache 摘要（含在线态）将队伍内存记录组装为下行 TeamInfo Protobuf 结构。
    */
    private static TeamInfo BuildTeamInfo(TeamRecord teamRecord, Dictionary<long, CenterPlayerSummary> summaryMap)
    {
        // 1. 初始化队伍基础属性
        var teamInfo = new TeamInfo
        {
            TeamId = teamRecord.TeamId,
            TargetDungeonId = teamRecord.TargetDungeonId,
            MaxMembers = teamRecord.MaxMembers
        };

        // 2. 遍历队员列表并基于 RoleCache 摘要补齐展示属性与在线状态
        foreach (var memberRoleId in teamRecord.MemberRoleIds)
        {
            summaryMap.TryGetValue(memberRoleId, out var roleSummary);
            teamInfo.Members.Add(new TeamMemberEntry
            {
                RoleId = memberRoleId,
                SectorId = roleSummary?.SectorId ?? 1,
                Name = roleSummary?.Name ?? $"角色{memberRoleId}",
                Profession = roleSummary?.Profession ?? 1,
                Level = roleSummary?.Level ?? 1,
                CombatPower = roleSummary?.CombatPower ?? 0L,
                IsLeader = memberRoleId == teamRecord.LeaderRoleId,
                Online = roleSummary?.Online ?? false
            });
        }
        return teamInfo;
    }

    /*
    功能：（Center.TeamMgrActor 邮箱内 -> Center.CenterPlayerInfoService）向队内全部成员定向广播最新 TeamUpdatePush。
    */
    private void BroadcastTeamUpdate(TeamRecord teamRecord, Dictionary<long, CenterPlayerSummary> summaryMap)
    {
        // 1. 组装最新队伍信息推送包
        var updatePush = new TeamUpdatePush { Team = BuildTeamInfo(teamRecord, summaryMap) };

        // 2. 逐个成员通过在线路由服务推送变更
        foreach (var memberRoleId in teamRecord.MemberRoleIds)
        {
            _playerMgrService.PushToRole(memberRoleId, updatePush);
        }
    }
}
