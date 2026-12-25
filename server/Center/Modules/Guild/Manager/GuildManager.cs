using Center.Modules.Cache.CenterPlayerInfo;
using Center.Modules.Cache.CenterPlayerInfo.Model;
using Center.Modules.Guild.Actor;
using Common.Db;
using Common.Db.Model;
using Common.Di;
using Common.Modules.Rank;
using Common.Mongo;
using Common.Time;
using MongoDB.Driver;
using Proto;
using Rpc;

namespace Center.Modules.Guild.Manager;

/*
 功能：Center 单公会核心管理器，运行于按 GuildId 分片的 GuildActor 邮箱上下文。
 独占持有与落库单个公会的 DbGuild，高并发处理捐献、科技升级、任免职位、修改公告、转让会长及来自 GuildMgrActor 的成员变更提交。
 */
public sealed class GuildManager
{
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private GuildProtoManager _guildProtoManager = null!;
    [Inject] private RankConfigModule _rankConfigModule = null!;
    [Inject] private RankRedisManager _rankRedisManager = null!;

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
