using Center.Modules.Guild.Actor;
using Center.Modules.Cache.CenterPlayerInfo;
using Center.Modules.Cache.CenterPlayerInfo.Model;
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
功能：Center 公会全生命周期管理器（按 SectorId 逻辑隔离，本服与跨服访问路径 100% 统一），运行于 GuildMgrActor 邮箱上下文。
*/
public sealed class GuildManager
{
    [Inject] private IdService _idService = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private GuildProtoManager _guildProtoManager = null!;
    [Inject] private RankConfigModule _rankConfigModule = null!;
    [Inject] private RankRedisManager _rankRedisManager = null!;

    /*
    功能：（Center.GuildMgrActor 邮箱内）获取或初始化本区服公会状态：未初始化时仅加载当前 SectorId 的公会与成员归属映射并写入 Actor State。
    */
    private static async Task<GuildMgrActorState> EnsureGuildStateAsync(GuildMgrActor guildMgrActor)
    {
        if (guildMgrActor.State is { } existingState)
        {
            return existingState;
        }

        var sectorId = guildMgrActor.Id.SectorId;
        var guildState = new GuildMgrActorState();
        var sectorGuilds = await GameDb.Global.DbGuild.Raw.Find(dbGuild => dbGuild.SectorId == sectorId).ToListAsync();
        foreach (var dbGuild in sectorGuilds)
        {
            guildState.Guilds[dbGuild.GuildId] = dbGuild;
            foreach (var member in dbGuild.Members)
            {
                guildState.RoleGuildMap[member.RoleId] = dbGuild.GuildId;
            }
        }

        guildMgrActor.SetState(guildState);
        return guildState;
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）查询角色本人所属公会详情，并按区服与关键字筛选排序返回前 50 个公会摘要。
    */
    public async Task<CenterGuildListAnswer> HandleGuildListAsync(GuildMgrActor actor, CenterGuildListAsk listAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态
        var state = await EnsureGuildStateAsync(actor);

        // 2. 筛选本区服前 50 个公会并批量并发从 RoleCacheActor 获取所有涉及成员的摘要
        var request = listAsk.Req ?? new GuildListReq();
        var keyword = (request.Keyword ?? string.Empty).Trim();
        var response = new GuildListResp { Code = ErrorCode.ErrOk };

        DbGuild? myGuild = null;
        if (state.RoleGuildMap.TryGetValue(listAsk.RoleId, out var myGuildId))
        {
            state.Guilds.TryGetValue(myGuildId, out myGuild);
        }

        var sectorGuilds = state.Guilds.Values
            .Where(guild => guild.SectorId == listAsk.SectorId)
            .Where(guild => string.IsNullOrEmpty(keyword) || guild.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(guild => guild.Level)
            .ThenByDescending(guild => guild.Members.Count)
            .Take(50)
            .ToList();

        var allRoleIds = new HashSet<long>();
        if (myGuild is not null)
        {
            allRoleIds.Add(myGuild.LeaderRoleId);
            foreach (var member in myGuild.Members)
            {
                allRoleIds.Add(member.RoleId);
            }
        }
        foreach (var dbGuild in sectorGuilds)
        {
            allRoleIds.Add(dbGuild.LeaderRoleId);
            foreach (var member in dbGuild.Members)
            {
                allRoleIds.Add(member.RoleId);
            }
        }

        var summaryMap = await _playerMgrService.GetPlayerInfosAsync(allRoleIds);

        // 3. 组装本人所属公会详情及本区服前 50 个公会摘要
        if (myGuild is not null)
        {
            response.MyGuild = BuildDetail(myGuild, summaryMap);
        }

        foreach (var dbGuild in sectorGuilds)
        {
            response.Guilds.Add(BuildSummary(dbGuild, summaryMap));
        }

        return new CenterGuildListAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = response };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）校验未入会与公会名唯一性、分配公会 ID、落库并同步在线绑定与公会排行榜。
    */
    public async Task<CenterGuildCreateAnswer> HandleGuildCreateAsync(GuildMgrActor actor, CenterGuildCreateAsk createAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态
        var state = await EnsureGuildStateAsync(actor);

        // 2. 校验角色未入会、公会名长度合法且在本区服未重名
        if (state.RoleGuildMap.ContainsKey(createAsk.RoleId))
        {
            return new CenterGuildCreateAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildAlreadyJoined, Message = "您已加入公会" };
        }
        var request = createAsk.Req ?? new GuildCreateReq();
        var guildName = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(guildName) || guildName.Length > 16)
        {
            return new CenterGuildCreateAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "公会名长度需在 1~16 字符之间" };
        }

        var duplicated = state.Guilds.Values.Any(guild =>
            guild.SectorId == createAsk.SectorId
            && string.Equals(guild.Name, guildName, StringComparison.OrdinalIgnoreCase));
        if (duplicated)
        {
            return new CenterGuildCreateAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNameDuplicate, Message = "本区服已存在同名公会" };
        }

        // 3. 申请全局唯一公会 ID 并初始化公会及创始会长成员记录
        var guildId = await _idService.NextGuildIdAsync();
        var nowMillis = GameClock.Global.NowMillis;
        var dbGuild = new DbGuild
        {
            GuildId = guildId,
            SectorId = createAsk.SectorId,
            Name = guildName,
            Level = 1,
            Fund = 0,
            LeaderRoleId = createAsk.RoleId,
            LeaderName = createAsk.RoleName,
            Notice = string.IsNullOrWhiteSpace(request.Notice) ? "欢迎加入本公会！" : request.Notice.Trim(),
            CreatedAt = nowMillis
        };
        dbGuild.Members.Add(new GuildMemberDoc
        {
            RoleId = createAsk.RoleId,
            Position = 4,
            JoinedAt = nowMillis
        });

        // 4. 先更新 Actor 内存索引再落库，同步在线路由绑定与排行榜并返回详情
        state.Guilds[guildId] = dbGuild;
        state.RoleGuildMap[createAsk.RoleId] = guildId;
        await GameDb.Global.DbGuild.InsertAsync(dbGuild);
        _playerMgrService.UpdateGuildBinding(createAsk.RoleId, guildId);
        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        await UpdateGuildRankAsync(dbGuild, summaryMap);

        return new CenterGuildCreateAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            GuildId = guildId,
            GuildName = guildName,
            Resp = new GuildCreateResp { Code = ErrorCode.ErrOk, Guild = BuildDetail(dbGuild, summaryMap) }
        };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）校验目标公会存在性、同区服与人数上限后加入成员，落库更新榜单并广播公会变更。
    */
    public async Task<CenterGuildJoinAnswer> HandleGuildJoinAsync(GuildMgrActor actor, CenterGuildJoinAsk joinAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态
        var state = await EnsureGuildStateAsync(actor);

        // 2. 校验角色未入会、目标公会存在且同区服、成员数未满上限
        if (state.RoleGuildMap.ContainsKey(joinAsk.RoleId))
        {
            return new CenterGuildJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildAlreadyJoined, Message = "您已加入公会" };
        }
        var request = joinAsk.Req ?? new GuildJoinReq();
        if (!state.Guilds.TryGetValue(request.GuildId, out var dbGuild) || dbGuild.SectorId != joinAsk.SectorId)
        {
            return new CenterGuildJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotFound, Message = "目标公会不存在" };
        }
        var maxMembers = 20 + dbGuild.Level * 5;
        if (dbGuild.Members.Count >= maxMembers)
        {
            return new CenterGuildJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildFull, Message = "公会成员已满" };
        }

        // 3. 写入新成员记录并同步 Actor 映射与 CenterPlayerMgr 公会绑定
        dbGuild.Members.Add(new GuildMemberDoc
        {
            RoleId = joinAsk.RoleId,
            Position = 1,
            JoinedAt = GameClock.Global.NowMillis
        });
        state.RoleGuildMap[joinAsk.RoleId] = dbGuild.GuildId;
        _playerMgrService.UpdateGuildBinding(joinAsk.RoleId, dbGuild.GuildId);

        // 4. 持久化落库、更新公会战力榜、广播成员变更并返回应答
        await GameDb.Global.DbGuild.ReplaceAsync(dbGuild);
        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        await UpdateGuildRankAsync(dbGuild, summaryMap);
        BroadcastGuildUpdate(dbGuild, summaryMap);

        return new CenterGuildJoinAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            GuildId = dbGuild.GuildId,
            GuildName = dbGuild.Name,
            Resp = new GuildJoinResp { Code = ErrorCode.ErrOk, Guild = BuildDetail(dbGuild, summaryMap), PendingApproval = false }
        };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）处理成员退会或会长解散公会；会长普通退会时自动顺延新会长，并广播同步状态。
    */
    public async Task<CenterGuildLeaveAnswer> HandleGuildLeaveAsync(GuildMgrActor actor, CenterGuildLeaveAsk leaveAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态，校验请求者当前已入会
        var state = await EnsureGuildStateAsync(actor);

        if (!state.RoleGuildMap.TryGetValue(leaveAsk.RoleId, out var guildId)
            || !state.Guilds.TryGetValue(guildId, out var dbGuild))
        {
            return new CenterGuildLeaveAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入任何公会" };
        }

        // 2. 若会长主动解散或公会仅剩最后一人，则彻底解散公会并清理全体成员绑定与删库
        var request = leaveAsk.Req ?? new GuildLeaveReq();
        if (dbGuild.LeaderRoleId == leaveAsk.RoleId && (request.Dissolve || dbGuild.Members.Count <= 1))
        {
            var memberIds = dbGuild.Members.Select(member => member.RoleId).ToList();
            state.Guilds.Remove(guildId);
            foreach (var memberId in memberIds)
            {
                state.RoleGuildMap.Remove(memberId);
                _playerMgrService.UpdateGuildBinding(memberId, 0L);
                _playerMgrService.PushToRole(memberId, new GuildUpdatePush());
            }
            await GameDb.Global.DbGuild.Raw.DeleteOneAsync(guild => guild.GuildId == guildId);
            return new CenterGuildLeaveAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = new GuildLeaveResp { Code = ErrorCode.ErrOk } };
        }

        // 3. 移除退会成员并解除在线公会绑定；若退会者为会长则按职位与入会时间顺延新会长
        dbGuild.Members.RemoveAll(member => member.RoleId == leaveAsk.RoleId);
        state.RoleGuildMap.Remove(leaveAsk.RoleId);
        _playerMgrService.UpdateGuildBinding(leaveAsk.RoleId, 0L);

        if (dbGuild.LeaderRoleId == leaveAsk.RoleId && dbGuild.Members.Count > 0)
        {
            var nextLeader = dbGuild.Members.OrderByDescending(member => member.Position).ThenBy(member => member.JoinedAt).First();
            nextLeader.Position = 4;
            dbGuild.LeaderRoleId = nextLeader.RoleId;
            var nextLeaderSummary = await _playerMgrService.GetPlayerInfoAsync(nextLeader.RoleId);
            dbGuild.LeaderName = nextLeaderSummary?.Name ?? $"角色{nextLeader.RoleId}";
        }

        // 4. 持久化落库、更新公会榜、广播最新公会详情并返回
        await GameDb.Global.DbGuild.ReplaceAsync(dbGuild);
        var summaryMap = await LoadGuildMemberSummariesAsync(dbGuild);
        await UpdateGuildRankAsync(dbGuild, summaryMap);
        BroadcastGuildUpdate(dbGuild, summaryMap);
        return new CenterGuildLeaveAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = new GuildLeaveResp { Code = ErrorCode.ErrOk } };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）校验副会长及以上权限，分派执行踢人、调整职位、修改公告与转让会长操作并广播更新。
    */
    public async Task<CenterGuildManageAnswer> HandleGuildManageAsync(GuildMgrActor actor, CenterGuildManageAsk manageAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态，校验已入会及操作者具备副会长及以上权限
        var state = await EnsureGuildStateAsync(actor);

        if (!state.RoleGuildMap.TryGetValue(manageAsk.RoleId, out var guildId)
            || !state.Guilds.TryGetValue(guildId, out var dbGuild))
        {
            return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }
        var operatorMember = dbGuild.Members.FirstOrDefault(member => member.RoleId == manageAsk.RoleId);
        if (operatorMember is null || operatorMember.Position < 3)
        {
            return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNoPermission, Message = "需要副会长及以上权限" };
        }

        // 2. 按操作类型分支执行：3=踢出成员、4=调整职位、5=修改公告、6=转让会长
        var request = manageAsk.Req ?? new GuildManageReq();
        switch (request.ActionType)
        {
            case 3:
                if (request.TargetRoleId == manageAsk.RoleId || request.TargetRoleId == dbGuild.LeaderRoleId)
                {
                    return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNoPermission, Message = "无法踢出该成员" };
                }
                dbGuild.Members.RemoveAll(member => member.RoleId == request.TargetRoleId);
                state.RoleGuildMap.Remove(request.TargetRoleId);
                _playerMgrService.UpdateGuildBinding(request.TargetRoleId, 0L);
                _playerMgrService.PushToRole(request.TargetRoleId, new GuildUpdatePush());
                break;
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
                return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "不支持的公会管理操作" };
        }

        // 3. 持久化公会变更、全员广播并返回最新详情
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
    功能：（Center.GuildMgrActor 邮箱内）累计成员捐献贡献与公会资金，达到阈值时自动升级公会并广播最新状态。
    */
    public async Task<CenterGuildDonateAnswer> HandleGuildDonateAsync(GuildMgrActor actor, CenterGuildDonateAsk donateAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态，校验角色已入会
        var state = await EnsureGuildStateAsync(actor);

        if (!state.RoleGuildMap.TryGetValue(donateAsk.RoleId, out var guildId)
            || !state.Guilds.TryGetValue(guildId, out var dbGuild))
        {
            return new CenterGuildDonateAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }

        // 2. 按捐献档位累加公会资金与个人总贡献，达标时触发公会升级
        var request = donateAsk.Req ?? new GuildDonateReq();
        var contribGain = request.DonateType == 2 ? 300 : 100;
        var fundGain = request.DonateType == 2 ? 500L : 150L;

        dbGuild.Fund += fundGain;
        var needFund = dbGuild.Level * 1000L;
        if (dbGuild.Fund >= needFund && dbGuild.Level < 10)
        {
            dbGuild.Level++;
        }

        var member = dbGuild.Members.FirstOrDefault(item => item.RoleId == donateAsk.RoleId);
        if (member is not null)
        {
            member.TotalDonate += contribGain;
        }

        // 3. 持久化落库、更新公会榜、广播变更并返回捐献收益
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
    功能：（Center.GuildMgrActor 邮箱内）校验公会科技等级上限与公会资金，扣费升级科技并落库广播。
    */
    public async Task<CenterGuildTechUpgradeAnswer> HandleGuildTechUpgradeAsync(GuildMgrActor actor, CenterGuildTechUpgradeAsk techAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态，校验角色已入会
        var state = await EnsureGuildStateAsync(actor);

        if (!state.RoleGuildMap.TryGetValue(techAsk.RoleId, out var guildId)
            || !state.Guilds.TryGetValue(guildId, out var dbGuild))
        {
            return new CenterGuildTechUpgradeAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }

        // 2. 校验目标科技未满级且公会资金充足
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

        // 3. 扣除公会资金、提升科技等级、落库并广播最新公会详情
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
    功能：（Center.GuildMgrActor 邮箱内）并发向各 RoleCacheActor 拉取当前公会全部成员及会长的摘要映射。
    */
    private Task<Dictionary<long, CenterPlayerSummary>> LoadGuildMemberSummariesAsync(DbGuild dbGuild)
    {
        var memberRoleIds = new List<long>(dbGuild.Members.Count + 1) { dbGuild.LeaderRoleId };
        foreach (var member in dbGuild.Members)
        {
            memberRoleIds.Add(member.RoleId);
        }
        return _playerMgrService.GetPlayerInfosAsync(memberRoleIds);
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）依据统一玩家摘要实时统计公会总战力。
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
    功能：（Center.GuildMgrActor 邮箱内）将公会持久化文档与实时摘要组装为公会列表摘要 GuildSummary。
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
    功能：（Center.GuildMgrActor 邮箱内）结合统一玩家摘要（含在线态）组装包含科技等级的完整 GuildDetail。
    */
    private GuildDetail BuildDetail(DbGuild dbGuild, Dictionary<long, CenterPlayerSummary> summaryMap)
    {
        // 1. 填充公会基础摘要与资金余额
        var detail = new GuildDetail
        {
            Summary = BuildSummary(dbGuild, summaryMap),
            Fund = dbGuild.Fund
        };

        // 2. 遍历公会成员并基于统一玩家摘要组装成员列表
        foreach (var member in dbGuild.Members)
        {
            summaryMap.TryGetValue(member.RoleId, out var playerInfo);
            detail.Members.Add(_guildProtoManager.BuildGuildMemberEntry(member, playerInfo));
        }

        // 3. 遍历公会科技字典组装科技键值对列表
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
    功能：（Center.GuildMgrActor 邮箱内 -> Center.CenterPlayerInfoService）向公会全体在线成员定向广播最新 GuildUpdatePush。
    */
    private void BroadcastGuildUpdate(DbGuild dbGuild, Dictionary<long, CenterPlayerSummary> summaryMap)
    {
        // 1. 组装公会全量详情推送消息
        var push = new GuildUpdatePush { Guild = BuildDetail(dbGuild, summaryMap) };

        // 2. 逐个成员通过在线路由服务推送更新
        foreach (var member in dbGuild.Members)
        {
            _playerMgrService.PushToRole(member.RoleId, push);
        }
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内 -> Redis 排行榜）按公会总战力刷新本区服公会排行榜分数与展示元数据。
    */
    private async Task UpdateGuildRankAsync(DbGuild dbGuild, Dictionary<long, CenterPlayerSummary> summaryMap)
    {
        // 1. 读取公会排行榜配置，未配置则跳过
        var rankConfig = _rankConfigModule.GetById((int)RankType.Guild);
        if (rankConfig is null)
        {
            return;
        }

        // 2. 计算公会总战力并写入 Redis ZSet 分数与元数据哈希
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
