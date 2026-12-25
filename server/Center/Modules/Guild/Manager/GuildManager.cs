using Center.Modules.Guild.Actor;
using Center.Modules.Player;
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
using Serilog;

namespace Center.Modules.Guild.Manager;

/*
功能：Center 公会全生命周期管理器（按 SectorId 逻辑隔离，本服与跨服访问路径 100% 统一），运行于 GuildMgrActor 邮箱上下文。
*/
public sealed class GuildManager
{
    [Inject] private IdService _idService = null!;
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;
    [Inject] private GuildProtoManager _guildProtoManager = null!;
    [Inject] private RankConfigModule _rankConfigModule = null!;
    [Inject] private RankRedisManager _rankRedisManager = null!;

    /*
    功能：（Center.GuildMgrActor 邮箱内）首次访问时从 MongoDB 懒加载全部公会及其成员归属索引至 Actor 内存态。
    */
    private static async Task EnsureLoadedAsync(GuildMgrActorState state)
    {
        // 1. 已加载则直接返回，避免重复查库
        if (state.LoadedFromDb)
        {
            return;
        }

        // 2. 全量拉取公会文档并建立公会表与角色归属映射
        var allGuilds = await GameDb.Global.DbGuild.Raw.Find(Builders<DbGuild>.Filter.Empty).ToListAsync();
        foreach (var dbGuild in allGuilds)
        {
            state.Guilds[dbGuild.GuildId] = dbGuild;
            foreach (var member in dbGuild.Members)
            {
                state.RoleGuildMap[member.RoleId] = dbGuild.GuildId;
            }
        }

        // 3. 标记公会内存态已加载完成
        state.LoadedFromDb = true;
    }

    /*
    功能：（Center.GuildService 定时任务 -> Center.GuildMgrActor）周期将脏公会文档与待删公会合并批量异步刷盘。
    */
    public async Task<GuildFlushAnswer> HandleGuildFlushAsync(GuildMgrActor guildMgrActor, GuildFlushAsk guildFlushAsk)
    {
        if (guildMgrActor.HasState())
        {
            await FlushDirtyToDbAsync(guildMgrActor.MustState());
        }
        return new GuildFlushAnswer { Ok = true };
    }

    /*
    功能：（Center 优雅停服 -> Center.GuildMgrActor）强制将全部脏公会刷盘后关闭 Actor。
    */
    public async Task<GuildShutdownAnswer> HandleGuildShutdownAsync(GuildMgrActor guildMgrActor, GuildShutdownAsk guildShutdownAsk)
    {
        if (guildMgrActor.HasState())
        {
            await FlushDirtyToDbAsync(guildMgrActor.MustState());
        }
        guildMgrActor.Close();
        return new GuildShutdownAnswer { Ok = true };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内 -> MongoDB）将所有公会新增/修改/解散变更合并为单次 BulkWrite 异步刷盘。
    */
    private static async Task FlushDirtyToDbAsync(GuildMgrActorState guildState)
    {
        if (guildState.DirtyUpsertGuildIds.Count == 0 && guildState.DirtyDeleteGuildIds.Count == 0)
        {
            return;
        }

        var writeModels = new List<WriteModel<DbGuild>>(guildState.DirtyUpsertGuildIds.Count + 1);
        foreach (var dirtyGuildId in guildState.DirtyUpsertGuildIds)
        {
            if (guildState.Guilds.TryGetValue(dirtyGuildId, out var dbGuild))
            {
                var filterDefinition = Builders<DbGuild>.Filter.Eq(item => item.GuildId, dirtyGuildId);
                writeModels.Add(new ReplaceOneModel<DbGuild>(filterDefinition, dbGuild) { IsUpsert = true });
            }
        }

        if (guildState.DirtyDeleteGuildIds.Count > 0)
        {
            var deleteGuildIds = guildState.DirtyDeleteGuildIds.ToList();
            var deleteFilter = Builders<DbGuild>.Filter.In(item => item.GuildId, deleteGuildIds);
            writeModels.Add(new DeleteManyModel<DbGuild>(deleteFilter));
        }

        try
        {
            if (writeModels.Count > 0)
            {
                await GameDb.Global.DbGuild.Raw.BulkWriteAsync(writeModels, new BulkWriteOptions { IsOrdered = false });
            }
            guildState.DirtyUpsertGuildIds.Clear();
            guildState.DirtyDeleteGuildIds.Clear();
        }
        catch (Exception exception)
        {
            Log.Error(exception, "GuildMgrActor 批量刷盘失败，保留脏标记等待重试 (upserts={Upserts}, deletes={Deletes})",
                guildState.DirtyUpsertGuildIds.Count, guildState.DirtyDeleteGuildIds.Count);
        }
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）查询角色本人所属公会详情，并按区服与关键字筛选排序返回前 50 个公会摘要。
    */
    public async Task<CenterGuildListAnswer> HandleGuildListAsync(GuildMgrActor actor, CenterGuildListAsk listAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态
        var state = actor.StateOrInsert(() => new GuildMgrActorState());
        await EnsureLoadedAsync(state);

        // 2. 填充请求者当前所属公会详情（若已入会）
        var request = listAsk.Req ?? new GuildListReq();
        var keyword = (request.Keyword ?? string.Empty).Trim();
        var response = new GuildListResp { Code = ErrorCode.ErrOk };

        if (state.RoleGuildMap.TryGetValue(listAsk.RoleId, out var myGuildId)
            && state.Guilds.TryGetValue(myGuildId, out var myGuild))
        {
            response.MyGuild = BuildDetail(myGuild);
        }

        // 3. 过滤本区服公会、按等级与人数倒序取前 50 条摘要并返回
        var sectorGuilds = state.Guilds.Values
            .Where(guild => guild.SectorId == listAsk.SectorId)
            .Where(guild => string.IsNullOrEmpty(keyword) || guild.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(guild => guild.Level)
            .ThenByDescending(guild => guild.Members.Count)
            .Take(50);

        foreach (var dbGuild in sectorGuilds)
        {
            response.Guilds.Add(BuildSummary(dbGuild));
        }

        return new CenterGuildListAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = response };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）校验未入会与公会名唯一性、分配公会 ID、落库并同步在线绑定与公会排行榜。
    */
    public async Task<CenterGuildCreateAnswer> HandleGuildCreateAsync(GuildMgrActor actor, CenterGuildCreateAsk createAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态
        var state = actor.StateOrInsert(() => new GuildMgrActorState());
        await EnsureLoadedAsync(state);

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
            Name = createAsk.RoleName,
            Profession = createAsk.Profession,
            Level = createAsk.Level,
            CombatPower = createAsk.CombatPower,
            Position = 4,
            JoinedAt = nowMillis
        });

        // 4. 刷新 Actor 内存索引、登记异步脏刷盘、更新在线路由绑定与排行榜并返回详情
        state.Guilds[guildId] = dbGuild;
        state.DirtyUpsertGuildIds.Add(guildId);
        state.DirtyDeleteGuildIds.Remove(guildId);
        state.RoleGuildMap[createAsk.RoleId] = guildId;
        _playerMgrService.UpdateGuildBinding(createAsk.RoleId, guildId);
        await UpdateGuildRankAsync(dbGuild);

        return new CenterGuildCreateAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            GuildId = guildId,
            GuildName = guildName,
            Resp = new GuildCreateResp { Code = ErrorCode.ErrOk, Guild = BuildDetail(dbGuild) }
        };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）校验目标公会存在性、同区服与人数上限后加入成员，落库更新榜单并广播公会变更。
    */
    public async Task<CenterGuildJoinAnswer> HandleGuildJoinAsync(GuildMgrActor actor, CenterGuildJoinAsk joinAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态
        var state = actor.StateOrInsert(() => new GuildMgrActorState());
        await EnsureLoadedAsync(state);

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
            Name = joinAsk.RoleName,
            Profession = joinAsk.Profession,
            Level = joinAsk.Level,
            CombatPower = joinAsk.CombatPower,
            Position = 1,
            JoinedAt = GameClock.Global.NowMillis
        });
        state.RoleGuildMap[joinAsk.RoleId] = dbGuild.GuildId;
        _playerMgrService.UpdateGuildBinding(joinAsk.RoleId, dbGuild.GuildId);

        // 4. 登记异步脏刷盘、更新公会战力榜、广播成员变更并返回应答
        state.DirtyUpsertGuildIds.Add(dbGuild.GuildId);
        state.DirtyDeleteGuildIds.Remove(dbGuild.GuildId);
        await UpdateGuildRankAsync(dbGuild);
        BroadcastGuildUpdate(dbGuild);

        return new CenterGuildJoinAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            GuildId = dbGuild.GuildId,
            GuildName = dbGuild.Name,
            Resp = new GuildJoinResp { Code = ErrorCode.ErrOk, Guild = BuildDetail(dbGuild), PendingApproval = false }
        };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）处理成员退会或会长解散公会；会长普通退会时自动顺延新会长，并广播同步状态。
    */
    public async Task<CenterGuildLeaveAnswer> HandleGuildLeaveAsync(GuildMgrActor actor, CenterGuildLeaveAsk leaveAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态，校验请求者当前已入会
        var state = actor.StateOrInsert(() => new GuildMgrActorState());
        await EnsureLoadedAsync(state);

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
            state.DirtyUpsertGuildIds.Remove(guildId);
            state.DirtyDeleteGuildIds.Add(guildId);
            foreach (var memberId in memberIds)
            {
                state.RoleGuildMap.Remove(memberId);
                _playerMgrService.UpdateGuildBinding(memberId, 0L);
                _playerMgrService.PushToRole(memberId, new GuildUpdatePush());
            }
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
            dbGuild.LeaderName = nextLeader.Name;
        }

        // 4. 登记异步脏刷盘、更新公会榜、广播最新公会详情并返回
        state.DirtyUpsertGuildIds.Add(dbGuild.GuildId);
        state.DirtyDeleteGuildIds.Remove(dbGuild.GuildId);
        await UpdateGuildRankAsync(dbGuild);
        BroadcastGuildUpdate(dbGuild);
        return new CenterGuildLeaveAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = new GuildLeaveResp { Code = ErrorCode.ErrOk } };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）校验副会长及以上权限，分派执行踢人、调整职位、修改公告与转让会长操作并广播更新。
    */
    public async Task<CenterGuildManageAnswer> HandleGuildManageAsync(GuildMgrActor actor, CenterGuildManageAsk manageAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态，校验已入会及操作者具备副会长及以上权限
        var state = actor.StateOrInsert(() => new GuildMgrActorState());
        await EnsureLoadedAsync(state);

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
                dbGuild.LeaderName = successor.Name;
                break;
            default:
                return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "不支持的公会管理操作" };
        }

        // 3. 登记异步脏刷盘、全员广播并返回最新详情
        state.DirtyUpsertGuildIds.Add(dbGuild.GuildId);
        state.DirtyDeleteGuildIds.Remove(dbGuild.GuildId);
        BroadcastGuildUpdate(dbGuild);
        return new CenterGuildManageAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new GuildManageResp { Code = ErrorCode.ErrOk, Guild = BuildDetail(dbGuild) }
        };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）累计成员捐献贡献与公会资金，达到阈值时自动升级公会并广播最新状态。
    */
    public async Task<CenterGuildDonateAnswer> HandleGuildDonateAsync(GuildMgrActor actor, CenterGuildDonateAsk donateAsk)
    {
        // 1. 获取并懒加载 GuildMgrActor 内存态，校验角色已入会
        var state = actor.StateOrInsert(() => new GuildMgrActorState());
        await EnsureLoadedAsync(state);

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

        // 3. 登记异步脏刷盘、更新公会榜、广播变更并返回捐献收益
        state.DirtyUpsertGuildIds.Add(dbGuild.GuildId);
        state.DirtyDeleteGuildIds.Remove(dbGuild.GuildId);
        await UpdateGuildRankAsync(dbGuild);
        BroadcastGuildUpdate(dbGuild);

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
        var state = actor.StateOrInsert(() => new GuildMgrActorState());
        await EnsureLoadedAsync(state);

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

        // 3. 扣除公会资金、提升科技等级、登记异步脏刷盘并广播最新公会详情
        dbGuild.Fund -= costFund;
        var nextLevel = currentLevel + 1;
        dbGuild.Techs[techKey] = nextLevel;
        state.DirtyUpsertGuildIds.Add(dbGuild.GuildId);
        state.DirtyDeleteGuildIds.Remove(dbGuild.GuildId);
        BroadcastGuildUpdate(dbGuild);

        return new CenterGuildTechUpgradeAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new GuildTechUpgradeResp { Code = ErrorCode.ErrOk, TechId = request.TechId, NewLevel = nextLevel }
        };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）将公会持久化文档组装为公会列表摘要 GuildSummary。
    */
    private GuildSummary BuildSummary(DbGuild dbGuild)
    {
        return new GuildSummary
        {
            GuildId = dbGuild.GuildId,
            SectorId = dbGuild.SectorId,
            Name = dbGuild.Name,
            Level = dbGuild.Level,
            MemberCount = dbGuild.Members.Count,
            MaxMembers = 20 + dbGuild.Level * 5,
            LeaderName = dbGuild.LeaderName,
            Notice = dbGuild.Notice,
            TotalPower = dbGuild.Members.Sum(member => member.CombatPower)
        };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）结合在线快照组装包含成员在线态与科技等级的完整 GuildDetail。
    */
    private GuildDetail BuildDetail(DbGuild dbGuild)
    {
        // 1. 填充公会基础摘要与资金余额
        var detail = new GuildDetail
        {
            Summary = BuildSummary(dbGuild),
            Fund = dbGuild.Fund
        };

        // 2. 遍历公会成员并结合 CenterPlayerMgr 在线快照组装成员列表
        foreach (var member in dbGuild.Members)
        {
            var isOnline = _playerMgrService.TryGetOnlineSnapshot(member.RoleId) is not null;
            detail.Members.Add(_guildProtoManager.BuildGuildMemberEntry(member, isOnline));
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
    功能：（Center.GuildMgrActor 邮箱内 -> Center.CenterPlayerMgrService）向公会全体在线成员定向广播最新 GuildUpdatePush。
    */
    private void BroadcastGuildUpdate(DbGuild dbGuild)
    {
        // 1. 组装公会全量详情推送消息
        var push = new GuildUpdatePush { Guild = BuildDetail(dbGuild) };

        // 2. 逐个成员通过在线路由服务推送更新
        foreach (var member in dbGuild.Members)
        {
            _playerMgrService.PushToRole(member.RoleId, push);
        }
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内 -> Redis 排行榜）按公会总战力刷新本区服公会排行榜分数与展示元数据。
    */
    private async Task UpdateGuildRankAsync(DbGuild dbGuild)
    {
        // 1. 读取公会排行榜配置，未配置则跳过
        var rankConfig = _rankConfigModule.GetById((int)RankType.Guild);
        if (rankConfig is null)
        {
            return;
        }

        // 2. 计算公会总战力并写入 Redis ZSet 分数与元数据哈希
        var redisKey = _rankConfigModule.ResolveRedisKey(rankConfig, dbGuild.SectorId);
        var totalPower = Math.Max(1L, dbGuild.Members.Sum(member => member.CombatPower));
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
