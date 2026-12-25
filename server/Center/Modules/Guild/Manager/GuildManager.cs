using Center.Modules.Cache.CenterPlayerInfo;
using Center.Modules.Cache.CenterPlayerInfo.Model;
using Center.Modules.Guild.Actor;
using Common.Actor;
using Common.Db;
using Common.Db.Model;
using Common.Di;
using Common.Modules.Id;
using Common.Modules.Rank;
using Common.Mongo;
using Common.Time;
using MongoDB.Driver;
using Proto;
using Rpc;

namespace Center.Modules.Guild.Manager;

/*
 功能：Center 公会两层核心管理器：
 1. GuildActor(GuildId) 独占持有单个公会的 DbGuild，高并发处理捐献、科技升级、改公告、任免与转让会长；
 2. GuildMgrActor(SectorId) 仅维护本区路由索引（GuildIds、GuildNameToId、RoleGuildMap），串行协调创会、入会、退会解散与审批踢人（防多人/多公会并发同意），单向调用 GuildActor 杜绝死锁。
 */
public sealed class GuildManager
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private IdService _idService = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private GuildProtoManager _guildProtoManager = null!;
    [Inject] private RankConfigModule _rankConfigModule = null!;
    [Inject] private RankRedisManager _rankRedisManager = null!;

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
     功能：（Center.GuildActor 邮箱内）获取或按 GuildId 懒加载单个公会的独占持久化文档（已解散或不存在时返回 null）。
     */
    private static async Task<DbGuild?> EnsureGuildDocAsync(GuildActor guildActor)
    {
        if (guildActor.State is { } existingState)
        {
            return existingState.GuildDoc;
        }

        var persistedDoc = await GameDb.Global.DbGuild.FindByIdAsync(guildActor.Id.GuildId);
        var guildActorState = new GuildActorState { GuildDoc = persistedDoc };
        guildActor.SetState(guildActorState);
        return persistedDoc;
    }

    ////////// 一、GuildMgrActor 串行协调逻辑（创会、入会、退会解散、审批/踢人、列表汇总） //////////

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
            var includeDetail = guildId == myGuildId;
            snapshotTasks.Add(_actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildSnapshotAsk, GuildSnapshotAnswer>(
                new GuildActorId(guildId),
                new GuildSnapshotAsk { IncludeDetail = includeDetail }));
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
     功能：（Center.GuildMgrActor 邮箱内）串行校验未入会与本区公会名唯一性，申请 GuildId 后通知新建 GuildActor 落库初始化并登记索引。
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
        var initAnswer = await _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildCreateInitAsk, GuildCreateInitAnswer>(
            new GuildActorId(guildId),
            new GuildCreateInitAsk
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
     功能：（Center.GuildMgrActor 邮箱内）串行校验未入会与目标公会归属本区，通知目标 GuildActor 校验人数上限加入成员并清理其他公会申请。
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

        var joinAnswer = await _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildJoinMemberAsk, GuildJoinMemberAnswer>(
            new GuildActorId(request.GuildId),
            new GuildJoinMemberAsk { RoleId = joinAsk.RoleId });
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
        var leaveAnswer = await _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildLeaveMemberAsk, GuildLeaveMemberAnswer>(
            new GuildActorId(guildId),
            new GuildLeaveMemberAsk { RoleId = leaveAsk.RoleId, Dissolve = request.Dissolve });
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
            await _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildRemoveApplicantAsk, GuildRemoveApplicantAnswer>(
                new GuildActorId(guildId),
                new GuildRemoveApplicantAsk { RoleId = request.TargetRoleId });
            return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildAlreadyJoined, Message = "目标玩家已加入其他公会" };
        }

        var membershipAnswer = await _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildManageMembershipAsk, GuildManageMembershipAnswer>(
            new GuildActorId(guildId),
            new GuildManageMembershipAsk
            {
                OperatorRoleId = manageAsk.RoleId,
                ActionType = request.ActionType,
                TargetRoleId = request.TargetRoleId
            });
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
     功能：（Center.GuildMgrActor 邮箱内）玩家入会成功后，并发通知本区其他 GuildActor 清理该玩家的残留入会申请。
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
            cleanupTasks.Add(_actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildRemoveApplicantAsk, GuildRemoveApplicantAnswer>(
                new GuildActorId(otherGuildId),
                new GuildRemoveApplicantAsk { RoleId = joinedRoleId }));
        }
        if (cleanupTasks.Count > 0)
        {
            await Task.WhenAll(cleanupTasks);
        }
    }

    ////////// 二、GuildActor 独占高并发逻辑（单公会内部捐献、科技、改公告、任免、转让会长与底层落库） //////////

    /*
     功能：（Center.GuildActor 邮箱内）高并发处理单公会每日捐献、资金累计与自动升级，落库并更新公会战力榜。
     */
    public async Task<CenterGuildDonateAnswer> HandleGuildDonateAsync(GuildActor guildActor, CenterGuildDonateAsk donateAsk)
    {
        var dbGuild = await EnsureGuildDocAsync(guildActor);
        if (dbGuild is null)
        {
            return new CenterGuildDonateAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }

        var member = dbGuild.Members.FirstOrDefault(item => item.RoleId == donateAsk.RoleId);
        if (member is null)
        {
            return new CenterGuildDonateAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入该公会" };
        }

        var request = donateAsk.Req ?? new GuildDonateReq();
        var contribGain = request.DonateType == 2 ? 300 : 100;
        var fundGain = request.DonateType == 2 ? 500L : 150L;

        dbGuild.Fund += fundGain;
        var needFund = dbGuild.Level * 1000L;
        if (dbGuild.Fund >= needFund && dbGuild.Level < 10)
        {
            dbGuild.Level++;
        }
        member.TotalDonate += contribGain;

        await GameDb.Global.DbGuild.ReplaceAsync(dbGuild);
        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        await UpdateGuildRankAsync(dbGuild, summaryMap);
        BroadcastGuildUpdate(dbGuild, summaryMap);

        return new CenterGuildDonateAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            ContribGained = contribGain,
            Resp = new GuildDonateResp
            {
                Code = ErrorCode.ErrOk,
                ContribGained = contribGain,
                GuildFund = dbGuild.Fund,
                GuildLevel = dbGuild.Level
            }
        };
    }

    /*
     功能：（Center.GuildActor 邮箱内）高并发处理单公会科技升级，扣减公会资金并落库广播。
     */
    public async Task<CenterGuildTechUpgradeAnswer> HandleGuildTechUpgradeAsync(GuildActor guildActor, CenterGuildTechUpgradeAsk techAsk)
    {
        var dbGuild = await EnsureGuildDocAsync(guildActor);
        if (dbGuild is null || !dbGuild.Members.Any(member => member.RoleId == techAsk.RoleId))
        {
            return new CenterGuildTechUpgradeAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }

        var request = techAsk.Req ?? new GuildTechUpgradeReq();
        var techKey = request.TechId.ToString();
        dbGuild.Techs.TryGetValue(techKey, out var currentLevel);
        if (currentLevel >= 10)
        {
            return new CenterGuildTechUpgradeAnswer { Ok = false, ErrorCode = (int)ErrorCode.GrowthMaxLevel, Message = "该公会科技已满级" };
        }

        var costFund = (currentLevel + 1) * 100L;
        if (dbGuild.Fund < costFund)
        {
            return new CenterGuildTechUpgradeAnswer { Ok = false, ErrorCode = (int)ErrorCode.CurrencyNotEnough, Message = "公会资金不足" };
        }

        dbGuild.Fund -= costFund;
        var nextLevel = currentLevel + 1;
        dbGuild.Techs[techKey] = nextLevel;
        await GameDb.Global.DbGuild.ReplaceAsync(dbGuild);
        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        BroadcastGuildUpdate(dbGuild, summaryMap);

        return new CenterGuildTechUpgradeAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new GuildTechUpgradeResp { Code = ErrorCode.ErrOk, TechId = request.TechId, NewLevel = nextLevel }
        };
    }

    /*
     功能：（Center.GuildActor 邮箱内）高并发处理单公会内部管理（4=调整职位、5=修改公告、6=转让会长），不阻塞其他公会。
     */
    public async Task<CenterGuildManageAnswer> HandleGuildInternalManageAsync(GuildActor guildActor, CenterGuildManageAsk manageAsk)
    {
        var dbGuild = await EnsureGuildDocAsync(guildActor);
        if (dbGuild is null)
        {
            return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }

        var operatorMember = dbGuild.Members.FirstOrDefault(member => member.RoleId == manageAsk.RoleId);
        if (operatorMember is null)
        {
            return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }
        if (operatorMember.Position < 3)
        {
            return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNoPermission, Message = "需要副会长及以上权限" };
        }

        var request = manageAsk.Req ?? new GuildManageReq();
        switch (request.ActionType)
        {
            case 4:
                var targetMember = dbGuild.Members.FirstOrDefault(member => member.RoleId == request.TargetRoleId);
                if (targetMember is null || request.NewPosition < 1 || request.NewPosition > 3)
                {
                    return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "目标成员或职位非法" };
                }
                targetMember.Position = request.NewPosition;
                break;

            case 5:
                dbGuild.Notice = (request.Notice ?? string.Empty).Trim();
                break;

            case 6:
                if (dbGuild.LeaderRoleId != manageAsk.RoleId)
                {
                    return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNoPermission, Message = "仅会长可转让职位" };
                }
                var successor = dbGuild.Members.FirstOrDefault(member => member.RoleId == request.TargetRoleId);
                if (successor is null)
                {
                    return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.RoleNotFound, Message = "目标成员不在公会中" };
                }
                operatorMember.Position = 1;
                successor.Position = 4;
                dbGuild.LeaderRoleId = successor.RoleId;
                var successorSummary = await _playerMgrService.GetPlayerInfoAsync(successor.RoleId);
                dbGuild.LeaderName = successorSummary?.Name ?? $"角色{successor.RoleId}";
                break;

            default:
                return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "不支持的公会内部管理操作" };
        }

        await GameDb.Global.DbGuild.ReplaceAsync(dbGuild);
        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        BroadcastGuildUpdate(dbGuild, summaryMap);
        return new CenterGuildManageAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new GuildManageResp { Code = ErrorCode.ErrOk, Guild = BuildDetail(dbGuild, summaryMap) }
        };
    }

    /*
     功能：（Center.GuildActor 邮箱内）响应 GuildMgrActor 创会初始化指令，插入 DbGuild 并刷新公会榜。
     */
    public async Task<GuildCreateInitAnswer> HandleGuildCreateInitAsync(GuildActor guildActor, GuildCreateInitAsk createInitAsk)
    {
        var nowMillis = GameClock.Global.NowMillis;
        var dbGuild = new DbGuild
        {
            GuildId = createInitAsk.GuildId,
            SectorId = createInitAsk.SectorId,
            Name = createInitAsk.Name,
            Level = 1,
            Fund = 0,
            LeaderRoleId = createInitAsk.LeaderRoleId,
            LeaderName = createInitAsk.LeaderName,
            Notice = createInitAsk.Notice,
            CreatedAt = nowMillis
        };
        dbGuild.Members.Add(new GuildMemberDoc
        {
            RoleId = createInitAsk.LeaderRoleId,
            Position = 4,
            JoinedAt = nowMillis
        });

        guildActor.SetState(new GuildActorState { GuildDoc = dbGuild });
        await GameDb.Global.DbGuild.InsertAsync(dbGuild);
        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        await UpdateGuildRankAsync(dbGuild, summaryMap);

        return new GuildCreateInitAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Guild = BuildDetail(dbGuild, summaryMap)
        };
    }

    /*
     功能：（Center.GuildActor 邮箱内）响应 GuildMgrActor 入会指令，校验成员上限、写入成员、落库更新榜单并广播。
     */
    public async Task<GuildJoinMemberAnswer> HandleGuildJoinMemberAsync(GuildActor guildActor, GuildJoinMemberAsk joinMemberAsk)
    {
        var dbGuild = await EnsureGuildDocAsync(guildActor);
        if (dbGuild is null)
        {
            return new GuildJoinMemberAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotFound, Message = "目标公会不存在" };
        }

        var maxMembers = 20 + dbGuild.Level * 5;
        if (dbGuild.Members.Count >= maxMembers)
        {
            return new GuildJoinMemberAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildFull, Message = "公会成员已满" };
        }

        dbGuild.Applicants.RemoveAll(applicant => applicant.RoleId == joinMemberAsk.RoleId);
        dbGuild.Members.Add(new GuildMemberDoc
        {
            RoleId = joinMemberAsk.RoleId,
            Position = 1,
            JoinedAt = GameClock.Global.NowMillis
        });

        await GameDb.Global.DbGuild.ReplaceAsync(dbGuild);
        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        await UpdateGuildRankAsync(dbGuild, summaryMap);
        BroadcastGuildUpdate(dbGuild, summaryMap);

        return new GuildJoinMemberAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            GuildName = dbGuild.Name,
            Guild = BuildDetail(dbGuild, summaryMap)
        };
    }

    /*
     功能：（Center.GuildActor 邮箱内）响应 GuildMgrActor 退会或解散指令，更新成员与会长顺延或删库解散。
     */
    public async Task<GuildLeaveMemberAnswer> HandleGuildLeaveMemberAsync(GuildActor guildActor, GuildLeaveMemberAsk leaveMemberAsk)
    {
        var dbGuild = await EnsureGuildDocAsync(guildActor);
        if (dbGuild is null || !dbGuild.Members.Any(member => member.RoleId == leaveMemberAsk.RoleId))
        {
            return new GuildLeaveMemberAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入任何公会" };
        }

        if (dbGuild.LeaderRoleId == leaveMemberAsk.RoleId && (leaveMemberAsk.Dissolve || dbGuild.Members.Count <= 1))
        {
            var memberIds = dbGuild.Members.Select(member => member.RoleId).ToList();
            var dissolvedName = dbGuild.Name;
            var guildId = dbGuild.GuildId;
            guildActor.SetState(new GuildActorState { GuildDoc = null });
            foreach (var memberId in memberIds)
            {
                _playerMgrService.PushToRole(memberId, new GuildUpdatePush());
            }
            await GameDb.Global.DbGuild.Raw.DeleteOneAsync(guild => guild.GuildId == guildId);

            var dissolveAnswer = new GuildLeaveMemberAnswer
            {
                Ok = true,
                ErrorCode = (int)ErrorCode.ErrOk,
                Dissolved = true,
                GuildName = dissolvedName
            };
            dissolveAnswer.RemovedRoleIds.AddRange(memberIds);
            return dissolveAnswer;
        }

        dbGuild.Members.RemoveAll(member => member.RoleId == leaveMemberAsk.RoleId);
        if (dbGuild.LeaderRoleId == leaveMemberAsk.RoleId && dbGuild.Members.Count > 0)
        {
            var nextLeader = dbGuild.Members.OrderByDescending(member => member.Position).ThenBy(member => member.JoinedAt).First();
            nextLeader.Position = 4;
            dbGuild.LeaderRoleId = nextLeader.RoleId;
            var nextLeaderSummary = await _playerMgrService.GetPlayerInfoAsync(nextLeader.RoleId);
            dbGuild.LeaderName = nextLeaderSummary?.Name ?? $"角色{nextLeader.RoleId}";
        }

        await GameDb.Global.DbGuild.ReplaceAsync(dbGuild);
        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        await UpdateGuildRankAsync(dbGuild, summaryMap);
        BroadcastGuildUpdate(dbGuild, summaryMap);

        var leaveAnswer = new GuildLeaveMemberAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Dissolved = false,
            GuildName = dbGuild.Name
        };
        leaveAnswer.RemovedRoleIds.Add(leaveMemberAsk.RoleId);
        return leaveAnswer;
    }

    /*
     功能：（Center.GuildActor 邮箱内）响应 GuildMgrActor 审批通过(1)、拒绝申请(2)或踢人(3)指令，执行权限与上限校验并落库广播。
     */
    public async Task<GuildManageMembershipAnswer> HandleGuildManageMembershipAsync(GuildActor guildActor, GuildManageMembershipAsk membershipAsk)
    {
        var dbGuild = await EnsureGuildDocAsync(guildActor);
        if (dbGuild is null)
        {
            return new GuildManageMembershipAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotFound, Message = "公会不存在" };
        }

        var operatorMember = dbGuild.Members.FirstOrDefault(member => member.RoleId == membershipAsk.OperatorRoleId);
        if (operatorMember is null || operatorMember.Position < 3)
        {
            return new GuildManageMembershipAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNoPermission, Message = "需要副会长及以上权限" };
        }

        var joined = false;
        var kicked = false;
        switch (membershipAsk.ActionType)
        {
            case 1:
                if (!dbGuild.Applicants.Any(applicant => applicant.RoleId == membershipAsk.TargetRoleId))
                {
                    return new GuildManageMembershipAnswer { Ok = false, ErrorCode = (int)ErrorCode.RoleNotFound, Message = "该入会申请不存在或已被其他管理员处理" };
                }
                var maxMembers = 20 + dbGuild.Level * 5;
                if (dbGuild.Members.Count >= maxMembers)
                {
                    return new GuildManageMembershipAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildFull, Message = "公会成员已满" };
                }
                dbGuild.Applicants.RemoveAll(applicant => applicant.RoleId == membershipAsk.TargetRoleId);
                dbGuild.Members.Add(new GuildMemberDoc
                {
                    RoleId = membershipAsk.TargetRoleId,
                    Position = 1,
                    JoinedAt = GameClock.Global.NowMillis
                });
                joined = true;
                break;

            case 2:
                dbGuild.Applicants.RemoveAll(applicant => applicant.RoleId == membershipAsk.TargetRoleId);
                break;

            case 3:
                if (membershipAsk.TargetRoleId == membershipAsk.OperatorRoleId || membershipAsk.TargetRoleId == dbGuild.LeaderRoleId)
                {
                    return new GuildManageMembershipAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNoPermission, Message = "无法踢出该成员" };
                }
                if (dbGuild.Members.RemoveAll(member => member.RoleId == membershipAsk.TargetRoleId) == 0)
                {
                    return new GuildManageMembershipAnswer { Ok = false, ErrorCode = (int)ErrorCode.RoleNotFound, Message = "目标成员不在公会中" };
                }
                _playerMgrService.PushToRole(membershipAsk.TargetRoleId, new GuildUpdatePush());
                kicked = true;
                break;

            default:
                return new GuildManageMembershipAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "不支持的成员管理操作" };
        }

        await GameDb.Global.DbGuild.ReplaceAsync(dbGuild);
        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        if (joined || kicked)
        {
            await UpdateGuildRankAsync(dbGuild, summaryMap);
        }
        BroadcastGuildUpdate(dbGuild, summaryMap);

        return new GuildManageMembershipAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Joined = joined,
            Kicked = kicked,
            Guild = BuildDetail(dbGuild, summaryMap)
        };
    }

    /*
     功能：（Center.GuildActor 邮箱内）清理已加入其他公会的玩家在本公会残留的申请记录。
     */
    public async Task<GuildRemoveApplicantAnswer> HandleGuildRemoveApplicantAsync(GuildActor guildActor, GuildRemoveApplicantAsk removeApplicantAsk)
    {
        var dbGuild = await EnsureGuildDocAsync(guildActor);
        if (dbGuild is not null && dbGuild.Applicants.RemoveAll(applicant => applicant.RoleId == removeApplicantAsk.RoleId) > 0)
        {
            await GameDb.Global.DbGuild.ReplaceAsync(dbGuild);
        }
        return new GuildRemoveApplicantAnswer { Ok = true };
    }

    /*
     功能：（Center.GuildActor 邮箱内）构建当前公会的实时摘要（及按需附带完整详情）供 GuildMgrActor 列表汇总使用。
     */
    public async Task<GuildSnapshotAnswer> HandleGuildSnapshotAsync(GuildActor guildActor, GuildSnapshotAsk snapshotAsk)
    {
        var dbGuild = await EnsureGuildDocAsync(guildActor);
        if (dbGuild is null)
        {
            return new GuildSnapshotAnswer { Ok = false };
        }

        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        var answer = new GuildSnapshotAnswer
        {
            Ok = true,
            Summary = BuildSummary(dbGuild, summaryMap)
        };
        if (snapshotAsk.IncludeDetail)
        {
            answer.Detail = BuildDetail(dbGuild, summaryMap);
        }
        return answer;
    }

    ////////// 内部辅助组装与推送方法 //////////

    /*
     功能：（Center.GuildActor 邮箱内）并发向 CenterPlayerInfoService 拉取当前公会全部成员、申请者及会长的摘要映射。
     */
    private Task<Dictionary<long, CenterPlayerSummary>> LoadGuildMemberSummariesAsync(DbGuild dbGuild)
    {
        var memberRoleIds = new List<long>(dbGuild.Members.Count + dbGuild.Applicants.Count + 1) { dbGuild.LeaderRoleId };
        foreach (var member in dbGuild.Members)
        {
            memberRoleIds.Add(member.RoleId);
        }
        foreach (var applicant in dbGuild.Applicants)
        {
            memberRoleIds.Add(applicant.RoleId);
        }
        return _playerMgrService.GetPlayerInfosAsync(memberRoleIds);
    }

    /*
     功能：（Center.GuildActor 邮箱内）依据统一玩家摘要实时统计公会总战力。
     */
    private static long CalculateGuildTotalPower(DbGuild dbGuild, Dictionary<long, CenterPlayerSummary> summaryMap)
    {
        var totalPower = 0L;
        foreach (var member in dbGuild.Members)
        {
            if (summaryMap.TryGetValue(member.RoleId, out var playerInfo))
            {
                totalPower += playerInfo.CombatPower;
            }
        }
        return totalPower;
    }

    /*
     功能：（Center.GuildActor 邮箱内）将公会持久化文档与实时摘要组装为公会列表摘要 GuildSummary。
     */
    private static GuildSummary BuildSummary(DbGuild dbGuild, Dictionary<long, CenterPlayerSummary> summaryMap)
    {
        summaryMap.TryGetValue(dbGuild.LeaderRoleId, out var leaderInfo);
        return new GuildSummary
        {
            GuildId = dbGuild.GuildId,
            SectorId = dbGuild.SectorId,
            Name = dbGuild.Name,
            Level = dbGuild.Level,
            MemberCount = dbGuild.Members.Count,
            MaxMembers = 20 + dbGuild.Level * 5,
            LeaderName = leaderInfo?.Name ?? dbGuild.LeaderName,
            Notice = dbGuild.Notice,
            TotalPower = CalculateGuildTotalPower(dbGuild, summaryMap)
        };
    }

    /*
     功能：（Center.GuildActor 邮箱内）结合统一玩家摘要（含在线态）组装包含成员、待审批申请与科技等级的完整 GuildDetail。
     */
    private GuildDetail BuildDetail(DbGuild dbGuild, Dictionary<long, CenterPlayerSummary> summaryMap)
    {
        var detail = new GuildDetail
        {
            Summary = BuildSummary(dbGuild, summaryMap),
            Fund = dbGuild.Fund
        };

        foreach (var member in dbGuild.Members)
        {
            summaryMap.TryGetValue(member.RoleId, out var playerInfo);
            detail.Members.Add(_guildProtoManager.BuildGuildMemberEntry(member, playerInfo));
        }
        foreach (var applicant in dbGuild.Applicants)
        {
            summaryMap.TryGetValue(applicant.RoleId, out var playerInfo);
            detail.Applicants.Add(_guildProtoManager.BuildGuildMemberEntry(applicant, playerInfo));
        }

        foreach (var techPair in dbGuild.Techs)
        {
            if (int.TryParse(techPair.Key, out var techId))
            {
                detail.Techs.Add(new IntPair { Key = techId, Value = techPair.Value });
            }
        }
        return detail;
    }

    /*
     功能：（Center.GuildActor 邮箱内 -> Center.CenterPlayerInfoService）向公会全体在线成员定向广播最新 GuildUpdatePush。
     */
    private void BroadcastGuildUpdate(DbGuild dbGuild, Dictionary<long, CenterPlayerSummary> summaryMap)
    {
        var push = new GuildUpdatePush { Guild = BuildDetail(dbGuild, summaryMap) };
        foreach (var member in dbGuild.Members)
        {
            _playerMgrService.PushToRole(member.RoleId, push);
        }
    }

    /*
     功能：（Center.GuildActor 邮箱内 -> Redis 排行榜）按公会总战力刷新本区服公会排行榜分数与展示元数据。
     */
    private async Task UpdateGuildRankAsync(DbGuild dbGuild, Dictionary<long, CenterPlayerSummary> summaryMap)
    {
        var rankConfig = _rankConfigModule.GetById((int)RankType.Guild);
        if (rankConfig is null)
        {
            return;
        }

        var redisKey = _rankConfigModule.ResolveRedisKey(rankConfig, dbGuild.SectorId);
        var totalPower = Math.Max(1L, CalculateGuildTotalPower(dbGuild, summaryMap));
        await _rankRedisManager.UpdateRankScoreAsync(redisKey, dbGuild.GuildId, totalPower);
        await _rankRedisManager.UpdateMetaAsync(new RankPlayerMeta
        {
            TargetId = dbGuild.GuildId,
            SectorId = dbGuild.SectorId,
            Name = dbGuild.Name,
            Profession = 0,
            Level = dbGuild.Level
        });
    }
}
