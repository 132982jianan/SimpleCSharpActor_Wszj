using Center.Modules.Cache.CenterPlayerInfo;
using Center.Modules.Guild;
using Center.Modules.GuildMgr.Actor;
using Common.Di;
using Common.Modules.Id;
using Common.Mongo;
using MongoDB.Driver;
using Proto;
using Rpc;

namespace Center.Modules.GuildMgr.Manager;

/*
 功能：Center 按区服分片的公会管理中枢管理器，运行于 GuildMgrActor(SectorId) 邮箱上下文。
 仅维护本区服路由索引（GuildIds、GuildNameToId、RoleGuildMap），串行协调创会、入会、退会解散、审批/踢人与列表汇总，通过 GuildService 单向驱动各 GuildActor。
 */
public sealed class GuildMgrManager
{
    [Inject] private IdService _idService = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private GuildService _guildService = null!;

    /*
     功能：（Center.GuildMgrActor 邮箱内）获取或懒加载本区服公会路由索引状态（仅存 ID/名称/角色归属，不重复持有 DbGuild）。
     */
    private static async Task<GuildMgrActorState> EnsureGuildMgrStateAsync(GuildMgrActor guildMgrActor)
    {
        if (guildMgrActor.State is { } existingState)
        {
            return existingState;
        }

        var sectorId = guildMgrActor.Id.SectorId;
        var guildMgrState = new GuildMgrActorState();
        var sectorGuilds = await GameDb.Global.DbGuild.Raw.Find(dbGuild => dbGuild.SectorId == sectorId).ToListAsync();
        foreach (var dbGuild in sectorGuilds)
        {
            guildMgrState.GuildIds.Add(dbGuild.GuildId);
            guildMgrState.GuildNameToId[dbGuild.Name] = dbGuild.GuildId;
            foreach (var member in dbGuild.Members)
            {
                guildMgrState.RoleGuildMap[member.RoleId] = dbGuild.GuildId;
            }
        }

        guildMgrActor.SetState(guildMgrState);
        return guildMgrState;
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）并发向本区各 GuildActor 拉取最新快照，组装本人公会详情与按等级/人数排序的前 50 个公会摘要。
     */
    public async Task<CenterGuildListAnswer> HandleGuildListAsync(GuildMgrActor guildMgrActor, CenterGuildListAsk listAsk)
    {
        var mgrState = await EnsureGuildMgrStateAsync(guildMgrActor);
        var request = listAsk.Req ?? new GuildListReq();
        var keyword = (request.Keyword ?? string.Empty).Trim();
        mgrState.RoleGuildMap.TryGetValue(listAsk.RoleId, out var myGuildId);

        var snapshotTasks = new List<Task<GuildSnapshotAnswer?>>(mgrState.GuildIds.Count);
        foreach (var guildId in mgrState.GuildIds)
        {
            snapshotTasks.Add(_guildService.GetGuildSnapshotAsync(guildId, includeDetail: guildId == myGuildId));
        }

        var snapshotAnswers = await Task.WhenAll(snapshotTasks);
        var response = new GuildListResp { Code = ErrorCode.ErrOk };
        var summaries = new List<GuildSummary>(snapshotAnswers.Length);

        foreach (var snapshotAnswer in snapshotAnswers)
        {
            if (snapshotAnswer is not { Ok: true, Summary: not null })
            {
                continue;
            }
            if (snapshotAnswer.Detail is not null && snapshotAnswer.Summary.GuildId == myGuildId)
            {
                response.MyGuild = snapshotAnswer.Detail;
            }
            if (string.IsNullOrEmpty(keyword) || snapshotAnswer.Summary.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                summaries.Add(snapshotAnswer.Summary);
            }
        }

        foreach (var summary in summaries
                     .OrderByDescending(item => item.Level)
                     .ThenByDescending(item => item.MemberCount)
                     .Take(50))
        {
            response.Guilds.Add(summary);
        }

        return new CenterGuildListAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = response };
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）串行校验未入会与本区公会名唯一性，申请 GuildId 后通过 GuildService 驱动新建 GuildActor 落库初始化并登记索引。
     */
    public async Task<CenterGuildCreateAnswer> HandleGuildCreateAsync(GuildMgrActor guildMgrActor, CenterGuildCreateAsk createAsk)
    {
        var mgrState = await EnsureGuildMgrStateAsync(guildMgrActor);
        if (mgrState.RoleGuildMap.ContainsKey(createAsk.RoleId))
        {
            return new CenterGuildCreateAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildAlreadyJoined, Message = "您已加入公会" };
        }

        var request = createAsk.Req ?? new GuildCreateReq();
        var guildName = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(guildName) || guildName.Length > 16)
        {
            return new CenterGuildCreateAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "公会名长度需在 1~16 字符之间" };
        }
        if (mgrState.GuildNameToId.ContainsKey(guildName))
        {
            return new CenterGuildCreateAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNameDuplicate, Message = "本区服已存在同名公会" };
        }

        var guildId = await _idService.NextGuildIdAsync();
        var notice = string.IsNullOrWhiteSpace(request.Notice) ? "欢迎加入本公会！" : request.Notice.Trim();
        var initAnswer = await _guildService.CreateGuildInitAsync(new GuildCreateInitAsk
        {
            GuildId = guildId,
            SectorId = guildMgrActor.Id.SectorId,
            Name = guildName,
            Notice = notice,
            LeaderRoleId = createAsk.RoleId,
            LeaderName = createAsk.RoleName
        });
        if (initAnswer is not { Ok: true, Guild: not null })
        {
            return new CenterGuildCreateAnswer
            {
                Ok = false,
                ErrorCode = initAnswer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy,
                Message = initAnswer?.Message ?? "创建公会失败"
            };
        }

        mgrState.GuildIds.Add(guildId);
        mgrState.GuildNameToId[guildName] = guildId;
        mgrState.RoleGuildMap[createAsk.RoleId] = guildId;
        _playerMgrService.UpdateGuildBinding(createAsk.RoleId, guildId);

        return new CenterGuildCreateAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            GuildId = guildId,
            GuildName = guildName,
            Resp = new GuildCreateResp { Code = ErrorCode.ErrOk, Guild = initAnswer.Guild }
        };
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）串行校验未入会与目标公会归属本区，通过 GuildService 驱动目标 GuildActor 校验人数上限加入成员并清理其他公会申请。
     */
    public async Task<CenterGuildJoinAnswer> HandleGuildJoinAsync(GuildMgrActor guildMgrActor, CenterGuildJoinAsk joinAsk)
    {
        var mgrState = await EnsureGuildMgrStateAsync(guildMgrActor);
        if (mgrState.RoleGuildMap.ContainsKey(joinAsk.RoleId))
        {
            return new CenterGuildJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildAlreadyJoined, Message = "您已加入公会" };
        }

        var request = joinAsk.Req ?? new GuildJoinReq();
        if (!mgrState.GuildIds.Contains(request.GuildId))
        {
            return new CenterGuildJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotFound, Message = "目标公会不存在" };
        }

        var joinAnswer = await _guildService.JoinGuildMemberAsync(request.GuildId, joinAsk.RoleId);
        if (joinAnswer is not { Ok: true, Guild: not null })
        {
            return new CenterGuildJoinAnswer
            {
                Ok = false,
                ErrorCode = joinAnswer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy,
                Message = joinAnswer?.Message ?? "加入公会失败"
            };
        }

        mgrState.RoleGuildMap[joinAsk.RoleId] = request.GuildId;
        _playerMgrService.UpdateGuildBinding(joinAsk.RoleId, request.GuildId);
        await ClearApplicantAcrossOtherGuildsAsync(mgrState, joinAsk.RoleId, request.GuildId);

        return new CenterGuildJoinAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            GuildId = request.GuildId,
            GuildName = joinAnswer.GuildName,
            Resp = new GuildJoinResp { Code = ErrorCode.ErrOk, Guild = joinAnswer.Guild, PendingApproval = false }
        };
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）串行协调成员退会或会长解散公会，同步清理 RoleGuildMap 与 GuildIds/名称索引。
     */
    public async Task<CenterGuildLeaveAnswer> HandleGuildLeaveAsync(GuildMgrActor guildMgrActor, CenterGuildLeaveAsk leaveAsk)
    {
        var mgrState = await EnsureGuildMgrStateAsync(guildMgrActor);
        if (!mgrState.RoleGuildMap.TryGetValue(leaveAsk.RoleId, out var guildId) || !mgrState.GuildIds.Contains(guildId))
        {
            return new CenterGuildLeaveAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入任何公会" };
        }

        var request = leaveAsk.Req ?? new GuildLeaveReq();
        var leaveAnswer = await _guildService.LeaveGuildMemberAsync(guildId, leaveAsk.RoleId, request.Dissolve);
        if (leaveAnswer is not { Ok: true })
        {
            return new CenterGuildLeaveAnswer
            {
                Ok = false,
                ErrorCode = leaveAnswer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy,
                Message = leaveAnswer?.Message ?? "退出公会失败"
            };
        }

        foreach (var removedRoleId in leaveAnswer.RemovedRoleIds)
        {
            mgrState.RoleGuildMap.Remove(removedRoleId);
            _playerMgrService.UpdateGuildBinding(removedRoleId, 0L);
        }

        if (leaveAnswer.Dissolved)
        {
            mgrState.GuildIds.Remove(guildId);
            if (!string.IsNullOrEmpty(leaveAnswer.GuildName))
            {
                mgrState.GuildNameToId.Remove(leaveAnswer.GuildName);
            }
        }

        return new CenterGuildLeaveAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = new GuildLeaveResp { Code = ErrorCode.ErrOk } };
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）串行协调跨公会敏感管理操作（1=审批通过、2=拒绝申请、3=踢出成员），防多人/多公会并发同意突破上限或重复入会。
     */
    public async Task<CenterGuildManageAnswer> HandleGuildMembershipManageAsync(GuildMgrActor guildMgrActor, CenterGuildManageAsk manageAsk)
    {
        var mgrState = await EnsureGuildMgrStateAsync(guildMgrActor);
        if (!mgrState.RoleGuildMap.TryGetValue(manageAsk.RoleId, out var guildId) || !mgrState.GuildIds.Contains(guildId))
        {
            return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }

        var request = manageAsk.Req ?? new GuildManageReq();
        if (request.ActionType is not (1 or 2 or 3))
        {
            return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "不支持的公会管理操作" };
        }

        if (request.ActionType == 1 && mgrState.RoleGuildMap.ContainsKey(request.TargetRoleId))
        {
            await _guildService.RemoveGuildApplicantAsync(guildId, request.TargetRoleId);
            return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildAlreadyJoined, Message = "目标玩家已加入其他公会" };
        }

        var membershipAnswer = await _guildService.ManageGuildMembershipAsync(guildId, manageAsk.RoleId, request.ActionType, request.TargetRoleId);
        if (membershipAnswer is not { Ok: true })
        {
            return new CenterGuildManageAnswer
            {
                Ok = false,
                ErrorCode = membershipAnswer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy,
                Message = membershipAnswer?.Message ?? "公会管理操作失败"
            };
        }

        if (membershipAnswer.Joined)
        {
            mgrState.RoleGuildMap[request.TargetRoleId] = guildId;
            _playerMgrService.UpdateGuildBinding(request.TargetRoleId, guildId);
            await ClearApplicantAcrossOtherGuildsAsync(mgrState, request.TargetRoleId, guildId);
        }
        else if (membershipAnswer.Kicked)
        {
            mgrState.RoleGuildMap.Remove(request.TargetRoleId);
            _playerMgrService.UpdateGuildBinding(request.TargetRoleId, 0L);
        }

        return new CenterGuildManageAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new GuildManageResp { Code = ErrorCode.ErrOk, Guild = membershipAnswer.Guild }
        };
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）玩家入会成功后，并发通过 GuildService 通知本区其他 GuildActor 清理该玩家的残留入会申请。
     */
    private async Task ClearApplicantAcrossOtherGuildsAsync(GuildMgrActorState mgrState, long joinedRoleId, long excludeGuildId)
    {
        var cleanupTasks = new List<Task<GuildRemoveApplicantAnswer?>>();
        foreach (var otherGuildId in mgrState.GuildIds)
        {
            if (otherGuildId == excludeGuildId)
            {
                continue;
            }
            cleanupTasks.Add(_guildService.RemoveGuildApplicantAsync(otherGuildId, joinedRoleId));
        }
        if (cleanupTasks.Count > 0)
        {
            await Task.WhenAll(cleanupTasks);
        }
    }
}
