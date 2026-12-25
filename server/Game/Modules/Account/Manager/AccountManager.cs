using Common.Context;
using Common.Db;
using Common.Db.Model;
using Common.Di;
using Common.Modules.Config;
using Common.Modules.Id;
using Common.Mongo;
using Common.Nacos;
using Common.Rpc;
using Common.Time;
using Game.ClientMessage;
using Game.Modules.Account.Actor;
using Game.Modules.Player;
using Game.Modules.Session;
using Game.Modules.Transfer.Model;
using MongoDB.Driver;
using Proto;
using Rpc;

namespace Game.Modules.Account.Manager;

/*
 功能：账号跨节点原子占位、同服/跨服顶号互踢、单库多区服多角色管理以及直连切服目标服接管管理器。
 */
public sealed class AccountManager
{
    private static readonly string[] NamePrefixes = ["苍穹", "烈焰", "星辰", "寒霜", "破晓", "暗影", "圣光", "疾风", "玄铁", "龙魂"];
    private static readonly string[] NameSuffixes = ["战神", "剑圣", "魔导", "行者", "游侠", "骑士", "影刃", "领主", "守望", "先驱"];

    [Inject] private PlayerRequestRegistry _requestRegistry = null!;
    [Inject] private SessionService _sessionService = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private AccountProtoManager _accountProtoManager = null!;
    [Inject] private IdService _idService = null!;
    [Inject] private GlobalConfigModule _globalConfigModule = null!;
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private Cluster _cluster = null!;

    /*
     功能：（Game.AccountActor 邮箱内）获取或初始化 AccountActor 内存状态。
     */
    private static AccountActorState EnsureAccountState(AccountActor accountActor)
    {
        if (accountActor.State is { } existingState)
        {
            return existingState;
        }

        var accountState = new AccountActorState();
        accountActor.SetState(accountState);
        return accountState;
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor -> 远端 Game / Game.SessionActor）处理常规账号登录，执行本服顶号校验、共享单 MongoDB 原子占位、跨服顶号通知以及区服角色列表下发。
     */
    public async Task<AccountLoginAnswer> HandleLoginAsync(AccountActor accountActor, AccountLoginAsk loginAsk, bool spawning)
    {
        var selfNodeId = NodeContext.NodeId.Id;
        var sectorId = selfNodeId;

        // 1. 本节点已有在线会话：先踢下旧会话并释放锁，拒绝本次新登录等待客户端安全重试
        if (!spawning && accountActor.State is { } existingState)
        {
            await CleanupActiveRoleAndSessionAsync(existingState, LogoutReason.LogoutOtherLogin, "账号在其他设备登录", isTransferOut: false);
            await ReleaseDbAccountLockAsync(existingState.AccountId, selfNodeId);
            accountActor.Close();
            return new AccountLoginAnswer
            {
                Ok = false,
                ErrorCode = (int)ErrorCode.LoginAlreadyLogin,
                Message = "账号已在本服其他连接在线，已触发顶号，请重试登录"
            };
        }

        // 2. 尝试在共享单 MongoDB 中原子抢占账号锁（空闲则占位，首次登录则插入新文档）
        var nowUtc = DateTime.UtcNow;
        var acquiredDoc = await TryAcquireDbAccountAsync(loginAsk.AccountId, loginAsk.LoginName, selfNodeId, nowUtc);

        // 3. 若抢占失败，查询现有占位状态：判断跨服传送中、旧节点失联接管或跨节点顶号互踢
        if (acquiredDoc is null)
        {
            var existingDoc = await GameDb.Global.DbAccount.FindByIdAsync(loginAsk.AccountId);
            if (existingDoc is not null)
            {
                if (existingDoc.TransferState == DbAccount.TransferStateTransferring
                    && existingDoc.TransferExpireAt.HasValue
                    && existingDoc.TransferExpireAt.Value > nowUtc)
                {
                    return new AccountLoginAnswer
                    {
                        Ok = false,
                        ErrorCode = (int)ErrorCode.ErrTransferInProgress,
                        Message = "角色正在跨服传送中，请稍候重试"
                    };
                }

                if (existingDoc.GameNodeId.HasValue)
                {
                    var oldNodeId = existingDoc.GameNodeId.Value;
                    var oldNodeAlive = NacosServiceDiscovery.Global.GetNode(NodeKind.Game, oldNodeId) is not null;
                    var isStale = !oldNodeAlive
                        || !existingDoc.LoginAt.HasValue
                        || (nowUtc - existingDoc.LoginAt.Value) >= TimeSpan.FromMinutes(1);

                    if (isStale)
                    {
                        // 旧节点已宕机或超时失联，直接原子接管
                        acquiredDoc = await ForceTakeoverStaleAccountAsync(loginAsk.AccountId, selfNodeId, nowUtc);
                    }
                    else
                    {
                        // 跨节点触发旧服顶号下线（Game.AccountActor -> 远端 Game）
                        _cluster.PostGame(oldNodeId, (gameRpcClient, callOptions) =>
                            gameRpcClient.KickAccountAsync(new GameKickAccountAsk
                            {
                                AccountId = loginAsk.AccountId,
                                Reason = (int)LogoutReason.LogoutOtherLogin,
                                Message = "账号在其他区服或设备登录"
                            }, callOptions));

                        accountActor.Close();
                        return new AccountLoginAnswer
                        {
                            Ok = false,
                            ErrorCode = (int)ErrorCode.LoginAlreadyLogin,
                            Message = "账号已在其他节点在线，已通知下线，请重新登录"
                        };
                    }
                }
            }
        }

        // 4. 若仍未拿到有效占位，关闭 Actor 并返回繁忙错误提示重试
        if (acquiredDoc is null)
        {
            accountActor.Close();
            return new AccountLoginAnswer
            {
                Ok = false,
                ErrorCode = (int)ErrorCode.ErrServerBusy,
                Message = "账号占位冲突，请稍后重试"
            };
        }

        // 5. 初始化 AccountActor 内存状态，查询本区服角色列表并向 SessionActor 推送登录成功应答
        var state = EnsureAccountState(accountActor);
        state.AccountId = loginAsk.AccountId;
        state.LoginName = loginAsk.LoginName;
        state.SectorId = sectorId;
        state.SessionId = loginAsk.SessionId;
        state.ActiveRoleId = 0L;
        state.TransferEpoch = acquiredDoc.TransferEpoch;

        var roles = await QuerySectorRolesAsync(loginAsk.AccountId, sectorId);
        var loginResp = _accountProtoManager.BuildAccountLoginResp(loginAsk.AccountId, sectorId, roles);
        _sessionService.PushMessage(loginAsk.SessionId, loginResp, loginAsk.AccountId, 0L);

        return new AccountLoginAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            SectorId = sectorId
        };
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor -> Game.PlayerActor）处理目标服直连切服登录，将 DbAccount 占位从 Transferring 原子交接至本节点并直接拉起 PlayerActor 加载最新 DbRole。
     */
    public async Task<AccountTransferLoginAnswer> HandleTransferLoginAsync(
        AccountActor accountActor,
        AccountTransferLoginAsk transferAsk,
        PendingTransferRecord pendingRecord)
    {
        var selfNodeId = NodeContext.NodeId.Id;
        var nowUtc = DateTime.UtcNow;

        // 1. 原子将 DbAccount 占位从 Transferring 交接至当前目标服
        var filter = Builders<DbAccount>.Filter.Where(account =>
            account.AccountId == transferAsk.AccountId
            && account.TransferEpoch <= transferAsk.TransferEpoch);
        var update = Builders<DbAccount>.Update
            .Set(account => account.GameNodeId, selfNodeId)
            .Set(account => account.LoginAt, nowUtc)
            .Set(account => account.TransferState, DbAccount.TransferStateNone)
            .Set(account => account.TargetNodeId, (int?)null)
            .Set(account => account.TransferExpireAt, (DateTime?)null)
            .Set(account => account.TransferEpoch, transferAsk.TransferEpoch);
        await GameDb.Global.DbAccount.Raw.UpdateOneAsync(filter, update);

        // 2. 初始化目标服 AccountActor 状态并直接绑定活跃角色
        var state = EnsureAccountState(accountActor);
        state.AccountId = transferAsk.AccountId;
        state.LoginName = transferAsk.LoginName;
        state.SectorId = transferAsk.SectorId;
        state.SessionId = transferAsk.SessionId;
        state.ActiveRoleId = transferAsk.RoleId;
        state.TransferEpoch = transferAsk.TransferEpoch;

        // 3. 直接拉起目标服 PlayerActor（从共享单 MongoDB 重新 Load 最新 DbRole）
        var enterAnswer = await _playerService.EnterGameAsync(new PlayerEnterGameAsk
        {
            AccountId = transferAsk.AccountId,
            LoginName = transferAsk.LoginName,
            RoleId = transferAsk.RoleId,
            SectorId = transferAsk.SectorId,
            SessionId = transferAsk.SessionId,
            IsTransferIn = true,
            TransferEpoch = transferAsk.TransferEpoch,
            TargetMapInstanceId = pendingRecord.TargetMapInstanceId,
            TargetMapId = pendingRecord.TargetMapId,
            TargetLineId = pendingRecord.TargetLineId,
            SpawnX = pendingRecord.SpawnX,
            SpawnY = pendingRecord.SpawnY,
            SpawnZ = pendingRecord.SpawnZ,
            ReservationToken = pendingRecord.ReservationToken
        });

        // 4. 若角色加载失败则回滚释放账号锁并销毁 AccountActor
        if (enterAnswer is not { Ok: true })
        {
            await ReleaseDbAccountLockAsync(transferAsk.AccountId, selfNodeId);
            accountActor.Close();
            return new AccountTransferLoginAnswer
            {
                Ok = false,
                ErrorCode = enterAnswer?.ErrorCode ?? (int)ErrorCode.ErrTransferInvalid,
                Message = enterAnswer?.Message ?? "切服角色加载失败"
            };
        }

        return new AccountTransferLoginAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk
        };
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor -> Game.PlayerActor）分发 Account 阶段客户端请求，并在首包并发窗口内将紧随选角的 Player 阶段消息保序转发给 PlayerActor。
     */
    public async Task<AccountClientMsgAnswer> HandleClientMsgAsync(AccountActor accountActor, AccountClientMsgAsk clientMsgAsk)
    {
        // 1. 校验账号状态及会话一致性，过滤旧连接残留报文
        var state = accountActor.State;
        if (state is null || state.SessionId != clientMsgAsk.SessionId)
        {
            return new AccountClientMsgAnswer { Ok = false };
        }

        // 2. 解析协议阶段并分发 Account 阶段处理器
        var msgId = (MsgId)clientMsgAsk.MsgId;
        var stage = _requestRegistry.GetStage(msgId);
        var payloadBytes = clientMsgAsk.Body.ToByteArray();

        if (stage == RequestStage.Account)
        {
            await _requestRegistry.DispatchAsync(RequestStage.Account, msgId, accountActor, payloadBytes);
            return new AccountClientMsgAnswer { Ok = true };
        }

        // 3. 兜底窗口：若客户端紧跟 PlayerLoginReq 发出 Player 阶段包，转发至已拉起的 PlayerActor
        if (stage == RequestStage.Player && state.ActiveRoleId > 0L)
        {
            _playerService.PostClientMsg(state.ActiveRoleId, state.SessionId, clientMsgAsk.MsgId, payloadBytes);
            return new AccountClientMsgAnswer { Ok = true };
        }

        return new AccountClientMsgAnswer { Ok = false };
    }

    /*
     功能：（Game.AccountActor -> Game.SessionActor）查询当前账号在当前区服下的未删除角色列表并推送给客户端。
     */
    public async Task HandleRoleListReqAsync(AccountActor accountActor, RoleListReq roleListReq)
    {
        // 1. 查询当前账号在当前区服下的全部有效角色
        var state = accountActor.MustState();
        var roles = await QuerySectorRolesAsync(state.AccountId, state.SectorId);

        // 2. 组装 RoleListResp 并通过 SessionService 下发客户端
        _sessionService.PushMessage(state.SessionId, _accountProtoManager.BuildRoleListResp(state.SectorId, roles), state.AccountId, 0L);
    }

    /*
     功能：（Game.AccountActor -> Game.SessionActor）校验角色名、职业、角色槽位与同服重名，初始化角色主档、货币、装备槽、技能与新手道具后入库并回包。
     */
    public async Task HandleRoleCreateReqAsync(AccountActor accountActor, RoleCreateReq roleCreateReq)
    {
        var state = accountActor.MustState();

        // 1. 校验角色昵称格式、职业配置、单服角色槽位上限以及同区服重名约束
        var roleName = (roleCreateReq.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(roleName) || roleName.Length > 16)
        {
            _sessionService.PushMessage(state.SessionId, _accountProtoManager.BuildRoleCreateResp(ErrorCode.RoleNameInvalid));
            return;
        }

        var professionConfig = _mmoConfigModule.Tables.TbProfessionConfig.GetOrDefault(roleCreateReq.Profession);
        if (professionConfig is null)
        {
            _sessionService.PushMessage(state.SessionId, _accountProtoManager.BuildRoleCreateResp(ErrorCode.ProfessionInvalid));
            return;
        }

        var existingRoles = await QuerySectorRolesAsync(state.AccountId, state.SectorId);
        if (existingRoles.Count >= _globalConfigModule.Current.MaxRolePerSector)
        {
            _sessionService.PushMessage(state.SessionId, _accountProtoManager.BuildRoleCreateResp(ErrorCode.RoleSlotFull));
            return;
        }

        var nameExists = await GameDb.Global.DbRole.Raw
            .Find(role => role.SectorId == state.SectorId && role.Name == roleName && !role.Deleted)
            .AnyAsync();
        if (nameExists)
        {
            _sessionService.PushMessage(state.SessionId, _accountProtoManager.BuildRoleCreateResp(ErrorCode.RoleNameDuplicate));
            return;
        }

        // 2. 分配全局唯一 RoleId 并初始化角色主档基础属性、出生坐标与初始货币
        var roleId = await _idService.NextRoleIdAsync();
        var globalConfig = _globalConfigModule.Current;
        var nowUtc = DateTime.UtcNow;
        var dbRole = new DbRole
        {
            RoleId = roleId,
            AccountId = state.AccountId,
            SectorId = state.SectorId,
            Name = roleName,
            Profession = professionConfig.Id,
            Level = 1,
            Exp = 0L,
            MapId = professionConfig.BirthMapId,
            PosX = professionConfig.SpawnX,
            PosY = 0f,
            PosZ = professionConfig.SpawnZ,
            HomeMapId = professionConfig.BirthMapId,
            HomePosX = professionConfig.SpawnX,
            HomePosZ = professionConfig.SpawnZ,
            CurrentNodeId = NodeContext.NodeId.Id,
            Hp = professionConfig.BaseHp,
            MaxHp = professionConfig.BaseHp,
            Mp = professionConfig.BaseMp,
            MaxMp = professionConfig.BaseMp,
            TalentPoints = 1,
            LastLoginAt = GameClock.Global.NowMillis,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        _playerService.AddCurrency(dbRole, CurrencyType.CurrencyGold, globalConfig.InitGold);
        _playerService.AddCurrency(dbRole, CurrencyType.CurrencyBindDiamond, globalConfig.InitBindDiamond);
        _playerService.AddCurrency(dbRole, CurrencyType.CurrencyDiamond, globalConfig.InitDiamond);

        // 3. 初始化 5 个装备部位槽位、装配职业初始 6 技能以及赠送新手药水、强化石与主线任务
        for (var slotIndex = 1; slotIndex <= 5; slotIndex++)
        {
            dbRole.EquipSlots.Add(new EquipSlotDoc { Slot = slotIndex });
        }

        var shortcutSlot = 1;
        foreach (var skillId in professionConfig.InitSkillIds)
        {
            var skillConfig = _mmoConfigModule.Tables.TbSkillConfig.GetOrDefault(skillId);
            var assignedSlot = (skillConfig is not null && (skillConfig.Category == 1 || skillConfig.Category == 2)) && shortcutSlot <= 6
                ? shortcutSlot++
                : 0;
            dbRole.Skills.Add(new SkillSlotDoc
            {
                SkillId = skillId,
                Level = 1,
                ShortcutSlot = assignedSlot,
                PassiveEnabled = true
            });
        }

        dbRole.BagItems.Add(new ItemDoc { Uid = await _idService.NextItemUidAsync(), ItemId = 1001, Count = 10, Bound = true, BagSlot = 0, Quality = 1 });
        dbRole.BagItems.Add(new ItemDoc { Uid = await _idService.NextItemUidAsync(), ItemId = 2001, Count = 10, Bound = false, BagSlot = 1, Quality = 2 });
        dbRole.Quests.Add(new QuestDoc { QuestId = 1001, Progress = 0, State = 1 });
        dbRole.Achievements["701"] = 1;

        // 4. 写入 MongoDB 并向客户端推送创角成功应答
        await GameDb.Global.DbRole.InsertAsync(dbRole);
        _sessionService.PushMessage(state.SessionId, _accountProtoManager.BuildRoleCreateResp(ErrorCode.ErrOk, dbRole));
    }

    /*
     功能：（Game.AccountActor -> Game.SessionActor）按账号与区服归属校验并逻辑删除指定角色，返回删角结果。
     */
    public async Task HandleRoleDeleteReqAsync(AccountActor accountActor, RoleDeleteReq roleDeleteReq)
    {
        // 1. 构造带账号与区服归属条件的逻辑删除更新语句并执行
        var state = accountActor.MustState();
        var filter = Builders<DbRole>.Filter.Where(role =>
            role.RoleId == roleDeleteReq.RoleId
            && role.AccountId == state.AccountId
            && role.SectorId == state.SectorId
            && !role.Deleted);
        var update = Builders<DbRole>.Update.Set(role => role.Deleted, true);
        var updateResult = await GameDb.Global.DbRole.Raw.UpdateOneAsync(filter, update);

        // 2. 根据实际修改行数下发删除结果应答
        var errorCode = updateResult.ModifiedCount > 0 ? ErrorCode.ErrOk : ErrorCode.RoleNotFound;
        _sessionService.PushMessage(state.SessionId, _accountProtoManager.BuildRoleDeleteResp(errorCode, roleDeleteReq.RoleId));
    }

    /*
     功能：（Game.AccountActor -> Game.SessionActor）随机拼接前缀、后缀与数字生成备选角色昵称并回包。
     */
    public Task HandleRoleRandomNameReqAsync(AccountActor accountActor, RoleRandomNameReq randomNameReq)
    {
        // 1. 从预置词库随机组合前缀、后缀与三位随机数字
        var state = accountActor.MustState();
        var prefix = NamePrefixes[Random.Shared.Next(NamePrefixes.Length)];
        var suffix = NameSuffixes[Random.Shared.Next(NameSuffixes.Length)];
        var randomDigits = Random.Shared.Next(100, 999);
        var randomName = $"{prefix}{suffix}{randomDigits}";

        // 2. 下发随机昵称应答
        _sessionService.PushMessage(state.SessionId, _accountProtoManager.BuildRoleRandomNameResp(randomName));
        return Task.CompletedTask;
    }

    /*
     功能：（Game.AccountActor -> Game.PlayerActor）校验角色归属与状态，必要时先下线旧角色，再调用 PlayerActor 加载主档进入游戏世界。
     */
    public async Task HandlePlayerLoginReqAsync(AccountActor accountActor, PlayerLoginReq playerLoginReq)
    {
        // 1. 从 MongoDB 校验目标角色存在且归属当前账号与当前区服
        var state = accountActor.MustState();
        var targetRole = await GameDb.Global.DbRole.FindByIdAsync(playerLoginReq.RoleId);
        if (targetRole is null
            || targetRole.Deleted
            || targetRole.AccountId != state.AccountId
            || targetRole.SectorId != state.SectorId)
        {
            _sessionService.PushMessage(state.SessionId, new PlayerLoginResp
            {
                Code = ErrorCode.RoleNotFound,
                SectorId = state.SectorId,
                ServerTime = GameClock.Global.NowMillis
            });
            return;
        }

        // 2. 若当前账号下仍有其他在线角色，先安全触发旧角色下线落库
        if (state.ActiveRoleId > 0L && state.ActiveRoleId != targetRole.RoleId)
        {
            await _playerService.OfflineAsync(state.ActiveRoleId, isTransferOut: false, "切换角色");
        }

        // 3. 记录活跃角色编号并同步请求 PlayerActor 完成进游戏初始化
        state.ActiveRoleId = targetRole.RoleId;
        var enterAnswer = await _playerService.EnterGameAsync(new PlayerEnterGameAsk
        {
            AccountId = state.AccountId,
            LoginName = state.LoginName,
            RoleId = targetRole.RoleId,
            SectorId = state.SectorId,
            SessionId = state.SessionId,
            IsTransferIn = false,
            TransferEpoch = state.TransferEpoch
        });

        // 4. 若 PlayerActor 进游戏失败，重置活跃角色并向客户端返回失败应答
        if (enterAnswer is not { Ok: true })
        {
            state.ActiveRoleId = 0L;
            _sessionService.PushMessage(state.SessionId, new PlayerLoginResp
            {
                Code = (ErrorCode)(enterAnswer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy),
                SectorId = state.SectorId,
                ServerTime = GameClock.Global.NowMillis
            });
        }
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor -> Game.PlayerActor）接收会话心跳，若当前账号已绑定在线角色则继续转发给 PlayerActor。
     */
    public Task<AccountHeartbeatAnswer> HandleHeartbeatAsync(AccountActor accountActor, AccountHeartbeatAsk heartbeatAsk)
    {
        var state = accountActor.State;
        if (state is not null && state.SessionId == heartbeatAsk.SessionId && state.ActiveRoleId > 0L)
        {
            _playerService.PostHeartbeat(state.ActiveRoleId, state.SessionId);
        }
        return Task.FromResult(new AccountHeartbeatAnswer { Ok = true });
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor -> Game.PlayerActor）处理会话断开或停服登出，通知活跃 PlayerActor 落库下线；非跨服切出时释放 DbAccount 占位并关闭 AccountActor。
     */
    public async Task<AccountLogoutAnswer> HandleLogoutAsync(AccountActor accountActor, AccountLogoutAsk logoutAsk)
    {
        // 1. 校验账号状态与会话编号，忽略已失效旧连接的延迟断链回调
        var state = accountActor.State;
        if (state is null || (logoutAsk.SessionId > 0L && state.SessionId != logoutAsk.SessionId))
        {
            return new AccountLogoutAnswer { Ok = true };
        }

        // 2. 若当前存在活跃角色，通知 PlayerActor 执行下线离图与落库
        if (state.ActiveRoleId > 0L)
        {
            await _playerService.OfflineAsync(state.ActiveRoleId, logoutAsk.IsTransferOut, logoutAsk.Reason);
            state.ActiveRoleId = 0L;
        }

        // 3. 切服迁出断开时绝不释放 DbAccount 占位（已原子标记为 Transferring 交接给目标服）
        if (!logoutAsk.IsTransferOut)
        {
            await ReleaseDbAccountLockAsync(state.AccountId, NodeContext.NodeId.Id);
        }

        // 4. 销毁当前 AccountActor
        accountActor.Close();
        return new AccountLogoutAnswer { Ok = true };
    }

    /*
     功能：（远端 Game -> GameRpcImpl -> Game.AccountActor -> Game.PlayerActor / Game.SessionActor）处理跨节点顶号强踢，依次清理在线角色、踢断旧会话并释放数据库账号锁。
     */
    public async Task<AccountKickAnswer> HandleKickAsync(AccountActor accountActor, AccountKickAsk kickAsk)
    {
        // 1. 依次执行活跃角色下线存盘、旧会话踢出以及数据库账号锁释放
        var state = accountActor.State;
        if (state is not null)
        {
            await CleanupActiveRoleAndSessionAsync(state, (LogoutReason)kickAsk.Reason, kickAsk.Message, isTransferOut: false);
            await ReleaseDbAccountLockAsync(state.AccountId, NodeContext.NodeId.Id);
        }

        // 2. 销毁当前 AccountActor
        accountActor.Close();
        return new AccountKickAnswer { Ok = true };
    }

    /*
     功能：（Game.AccountActor -> Game.PlayerActor / Game.SessionActor）统一清理当前账号绑定的在线角色与前端会话连接。
     */
    private async Task CleanupActiveRoleAndSessionAsync(
        AccountActorState state,
        LogoutReason logoutReason,
        string message,
        bool isTransferOut)
    {
        // 1. 若有活跃角色，先同步通知 PlayerActor 下线并落库
        if (state.ActiveRoleId > 0L)
        {
            await _playerService.OfflineAsync(state.ActiveRoleId, isTransferOut, message);
            state.ActiveRoleId = 0L;
        }

        // 2. 若有绑定会话，通知 SessionActor 下发踢出原因并关闭连接
        if (state.SessionId > 0L)
        {
            _sessionService.KickSession(state.SessionId, logoutReason, message);
            state.SessionId = 0L;
        }
    }

    /*
     功能：（Game.AccountActor 邮箱内）从共享 MongoDB 按最近登录时间倒序查询账号在指定区服下的未删除角色列表。
     */
    private static Task<List<DbRole>> QuerySectorRolesAsync(string accountId, int sectorId)
    {
        return GameDb.Global.DbRole.Raw
            .Find(role => role.AccountId == accountId && role.SectorId == sectorId && !role.Deleted)
            .SortByDescending(role => role.LastLoginAt)
            .ToListAsync();
    }

    /*
     功能：（Game.AccountActor 邮箱内）在共享 MongoDB 中尝试原子占位账号文档：已存在且空闲则更新占位，不存在则首次插入。
     */
    private static async Task<DbAccount?> TryAcquireDbAccountAsync(string accountId, string loginName, int selfNodeId, DateTime nowUtc)
    {
        // 1. 优先尝试原子抢占已存在且处于空闲状态（GameNodeId == null）的账号文档
        var freeFilter = Builders<DbAccount>.Filter.And(
            Builders<DbAccount>.Filter.Eq(account => account.AccountId, accountId),
            Builders<DbAccount>.Filter.Eq(account => account.GameNodeId, (int?)null));
        var acquireUpdate = Builders<DbAccount>.Update
            .Set(account => account.GameNodeId, selfNodeId)
            .Set(account => account.LoginAt, nowUtc)
            .Set(account => account.TransferState, DbAccount.TransferStateNone)
            .Set(account => account.TargetNodeId, (int?)null)
            .Set(account => account.TransferExpireAt, (DateTime?)null);
        var updatedDoc = await GameDb.Global.DbAccount.Raw.FindOneAndUpdateAsync(
            freeFilter,
            acquireUpdate,
            new FindOneAndUpdateOptions<DbAccount> { ReturnDocument = ReturnDocument.After });
        if (updatedDoc is not null)
        {
            return updatedDoc;
        }

        // 2. 文档不存在时首次创建并直接归属当前 Game 节点占位
        var newDoc = new DbAccount
        {
            AccountId = accountId,
            LoginName = loginName,
            GameNodeId = selfNodeId,
            LoginAt = nowUtc,
            TransferState = DbAccount.TransferStateNone,
            LastSectorId = selfNodeId,
            CreatedAt = nowUtc
        };
        var inserted = await GameDb.Global.DbAccount.InsertAsync(newDoc);
        return inserted ? newDoc : null;
    }

    /*
     功能：（Game.AccountActor 邮箱内）旧节点已失联或超时僵尸占位时，强制原子接管 DbAccount 归属到本节点。
     */
    private static Task<DbAccount?> ForceTakeoverStaleAccountAsync(string accountId, int selfNodeId, DateTime nowUtc)
    {
        var filter = Builders<DbAccount>.Filter.Eq(account => account.AccountId, accountId);
        var update = Builders<DbAccount>.Update
            .Set(account => account.GameNodeId, selfNodeId)
            .Set(account => account.LoginAt, nowUtc)
            .Set(account => account.TransferState, DbAccount.TransferStateNone)
            .Set(account => account.TargetNodeId, (int?)null)
            .Set(account => account.TransferExpireAt, (DateTime?)null);
        return GameDb.Global.DbAccount.Raw.FindOneAndUpdateAsync<DbAccount?>(
            filter,
            update,
            new FindOneAndUpdateOptions<DbAccount, DbAccount?> { ReturnDocument = ReturnDocument.After });
    }

    /*
     功能：（Game.AccountActor 邮箱内）仅当 DbAccount 仍归属本节点且未处于切服交接态时，条件原子释放账号在线占位。
     */
    private static Task ReleaseDbAccountLockAsync(string accountId, int selfNodeId)
    {
        var filter = Builders<DbAccount>.Filter.Where(account =>
            account.AccountId == accountId
            && account.GameNodeId == selfNodeId
            && account.TransferState == DbAccount.TransferStateNone);
        var update = Builders<DbAccount>.Update
            .Set(account => account.GameNodeId, (int?)null)
            .Set(account => account.LoginAt, (DateTime?)null);
        return GameDb.Global.DbAccount.Raw.UpdateOneAsync(filter, update);
    }
}
