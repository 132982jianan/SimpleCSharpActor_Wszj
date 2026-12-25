using System.Collections.Concurrent;
using Common.Context;
using Common.Db;
using Common.Db.Model;
using Common.Di;
using Common.Modules.Config;
using Common.Modules.Event;
using Common.Modules.Id;
using Common.Modules.Rank;
using Common.Mongo;
using Common.Rpc;
using Common.Time;
using Game.ClientMessage;
using Game.Modules.Event;
using Game.Modules.Map;
using Game.Modules.Player.Actor;
using Game.Modules.Session;
using Google.Protobuf;
using MongoDB.Driver;
using Proto;
using Rpc;

namespace Game.Modules.Player.Manager;

/*
 功能：PlayerActor 核心业务管理器，负责角色主档加载、脏存盘、单 MongoDB 极简直连切服迁出、地图战斗回调结算、经验升级与排行榜/红点同步。
 */
public sealed class PlayerManager
{
    [Inject] private PlayerRequestRegistry _requestRegistry = null!;
    [Inject] private SessionService _sessionService = null!;
    [Inject] private MapService _mapService = null!;
    [Inject] private PlayerAttrManager _attrManager = null!;
    [Inject] private PlayerProtoManager _playerProtoManager = null!;
    [Inject] private EventService _eventService = null!;
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private IdService _idService = null!;
    [Inject] private RankConfigModule _rankConfigModule = null!;
    [Inject] private RankRedisManager _rankRedisManager = null!;
    [Inject] private Cluster _cluster = null!;

    private readonly ConcurrentDictionary<long, int> _onlineRoleSectors = new();
    private readonly ConcurrentDictionary<long, MapInspectPlayerResp> _onlineInspectSnapshots = new();

    /*
     功能：（GameStart / DaemonRpcImpl -> Game.PlayerManager）读取本节点当前已登记在线的角色总数。
     */
    public int OnlinePlayerCount
    {
        get
        {
            return _onlineRoleSectors.Count;
        }
    }

    /*
     功能：（Game.PlayerService -> Game.PlayerManager）按区服过滤条件获取本节点全部在线角色编号集合（sectorFilter <= 0 表示全量）。
     */
    public List<long> GetOnlineRoleIds(int sectorFilter)
    {
        if (sectorFilter <= 0)
        {
            return _onlineRoleSectors.Keys.ToList();
        }
        return _onlineRoleSectors.Where(pair => pair.Value == sectorFilter).Select(pair => pair.Key).ToList();
    }

    /*
     功能：（Game.PlayerActor 邮箱内）获取或初始化 PlayerActor 内存状态。
     */
    private static PlayerActorState EnsurePlayerState(PlayerActor playerActor)
    {
        if (playerActor.State is { } existingState)
        {
            return existingState;
        }

        var playerState = new PlayerActorState();
        playerActor.SetState(playerState);
        return playerState;
    }

    /*
     功能：（Game.AccountActor -> Game.PlayerActor -> Game.SessionActor / Center）从共享单 MongoDB 加载角色主档，校正安全出生点、重算基础属性、触发跨天与登录事件、下发登录全量视图并上报 Center 在线路由。
     */
    public async Task<PlayerEnterGameAnswer> HandleEnterGameAsync(PlayerActor playerActor, PlayerEnterGameAsk enterAsk)
    {
        // 1. 从共享单 MongoDB 加载最新 DbRole 主档并校验有效性
        var dbRole = await GameDb.Global.DbRole.FindByIdAsync(enterAsk.RoleId);
        if (dbRole is null || dbRole.Deleted)
        {
            return new PlayerEnterGameAnswer { Ok = false, ErrorCode = (int)ErrorCode.RoleNotFound, Message = "角色不存在" };
        }

        // 2. 区分跨服切入与常规登录，确定目标地图实例、分线与安全坐标（本服掉线防卡在副本或跨服图）
        var targetMapInstanceId = enterAsk.TargetMapInstanceId;
        var targetLineId = Math.Max(1, enterAsk.TargetLineId);
        if (enterAsk.IsTransferIn && enterAsk.TargetMapId > 0)
        {
            dbRole.MapId = enterAsk.TargetMapId;
            dbRole.PosX = enterAsk.SpawnX;
            dbRole.PosY = enterAsk.SpawnY;
            dbRole.PosZ = enterAsk.SpawnZ;
            dbRole.PendingMapTarget = null;
        }
        else if (!NodeContext.IsCrossGame)
        {
            var currentMapCfg = _mmoConfigModule.Tables.TbMapConfig.GetOrDefault(dbRole.MapId);
            if (currentMapCfg is null || currentMapCfg.IsCross || currentMapCfg.IsDungeon)
            {
                dbRole.MapId = dbRole.HomeMapId > 0 ? dbRole.HomeMapId : 101;
                dbRole.PosX = dbRole.HomePosX > 0 ? dbRole.HomePosX : 50f;
                dbRole.PosZ = dbRole.HomePosZ > 0 ? dbRole.HomePosZ : 50f;
            }
            dbRole.PendingMapTarget = null;
        }

        dbRole.CurrentNodeId = NodeContext.NodeId.Id;
        dbRole.LastLoginAt = GameClock.Global.NowMillis;
        dbRole.UpdatedAt = DateTime.UtcNow;

        // 3. 初始化 PlayerActor 内存状态、重算基础属性快照并登记本地在线索引
        var state = EnsurePlayerState(playerActor);
        state.AccountId = enterAsk.AccountId;
        state.LoginName = enterAsk.LoginName;
        state.SessionId = enterAsk.SessionId;
        state.DbRole = dbRole;
        state.CurrentMapInstanceId = targetMapInstanceId;
        state.CurrentLineId = targetLineId;
        state.IsTransferringOut = false;
        state.BaseAttrsSnapshot = _attrManager.RecalculateBaseAttrs(dbRole);
        state.Dirty = true;

        _onlineRoleSectors[dbRole.RoleId] = dbRole.SectorId;
        RefreshOnlineInspectSnapshot(dbRole);

        // 4. 检测逻辑跨天并发布领域事件（PlayerDayChangedEvent / PlayerLoginEvent）
        var todayKey = GameClock.Global.CurrentDayKey();
        if (!string.Equals(dbRole.LastModuleSyncDay, todayKey, StringComparison.Ordinal))
        {
            dbRole.LastModuleSyncDay = todayKey;
            dbRole.DailyActivity = 0;
            await _eventService.PublishAsync(new PlayerDayChangedEvent(playerActor, todayKey));
        }

        await _eventService.PublishAsync(new PlayerLoginEvent(playerActor, enterAsk.IsTransferIn));

        // 5. 组装 RoleDetail 下发登录成功包（TransferLoginResp 或 PlayerLoginResp）与 PlayerLoginFinishPush（同时回写 SessionActor RoleId）
        var roleDetail = _playerProtoManager.BuildRoleDetail(dbRole, state.TeamId, state.CurrentLineId, state.BaseAttrsSnapshot, todayKey);
        if (enterAsk.IsTransferIn)
        {
            _sessionService.PushMessage(state.SessionId, new TransferLoginResp
            {
                Code = ErrorCode.ErrOk,
                Role = roleDetail,
                SectorId = dbRole.SectorId,
                ServerTime = GameClock.Global.NowMillis,
                IsCrossServer = NodeContext.IsCrossGame
            }, state.AccountId, dbRole.RoleId);
        }
        else
        {
            _sessionService.PushMessage(state.SessionId, new PlayerLoginResp
            {
                Code = ErrorCode.ErrOk,
                Role = roleDetail,
                SectorId = dbRole.SectorId,
                ServerTime = GameClock.Global.NowMillis,
                IsCrossServer = NodeContext.IsCrossGame
            }, state.AccountId, dbRole.RoleId);
        }

        _sessionService.PushMessage(state.SessionId, new PlayerLoginFinishPush
        {
            RoleId = dbRole.RoleId,
            MapId = dbRole.MapId,
            LineId = state.CurrentLineId,
            IsCrossServer = NodeContext.IsCrossGame,
            ServerTime = GameClock.Global.NowMillis
        }, state.AccountId, dbRole.RoleId);

        // 6. 推送红点汇总、刷新多维排行榜并异步上报 Center 全局在线路由
        PushRedPoints(state);
        await SyncRoleRanksAsync(dbRole);

        _cluster.PostCenter((centerRpcClient, callOptions) =>
            centerRpcClient.PlayerOnlineAsync(new CenterPlayerOnlineAsk
            {
                AccountId = state.AccountId,
                RoleId = dbRole.RoleId,
                SectorId = dbRole.SectorId,
                CurrentNodeId = NodeContext.NodeId.Id,
                Name = dbRole.Name,
                Profession = dbRole.Profession,
                Level = dbRole.Level,
                CombatPower = dbRole.CombatPower,
                MapId = dbRole.MapId,
                LineId = state.CurrentLineId,
                GuildId = dbRole.GuildId
            }, callOptions));

        return new PlayerEnterGameAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk };
    }

    /*
     功能：（Game.SessionActor / Game.AccountActor -> Game.PlayerActor）校验会话一致性与切出保护标志后，按注册表分发 Player 阶段客户端上行请求。
     */
    public async Task<PlayerClientMsgAnswer> HandleClientMsgAsync(PlayerActor playerActor, PlayerClientMsgAsk clientMsgAsk)
    {
        // 1. 过滤已关闭、旧会话或正在跨服迁出状态的残留客户端报文
        var state = playerActor.State;
        if (state is null || state.SessionId != clientMsgAsk.SessionId || state.IsTransferringOut)
        {
            return new PlayerClientMsgAnswer { Ok = false };
        }

        // 2. 通过 PlayerRequestRegistry 反序列化并执行对应的客户端业务处理器
        var msgId = (MsgId)clientMsgAsk.MsgId;
        var dispatched = await _requestRegistry.DispatchAsync(RequestStage.Player, msgId, playerActor, clientMsgAsk.Body.ToByteArray());
        return new PlayerClientMsgAnswer { Ok = dispatched };
    }

    /*
     功能：（Game.SessionActor -> Game.PlayerActor -> Game.SessionActor）处理玩家在线心跳，检测逻辑跨天并重置日常活跃度后推送 PlayerDayChangedPush。
     */
    public Task<PlayerHeartbeatAnswer> HandleHeartbeatAsync(PlayerActor playerActor, PlayerHeartbeatAsk heartbeatAsk)
    {
        var state = playerActor.State;
        if (state is not null)
        {
            // 1. 比对当前逻辑日与角色上次同步逻辑日，跨天则重置日常活跃度并标脏
            var todayKey = GameClock.Global.CurrentDayKey();
            if (!string.Equals(state.DbRole.LastModuleSyncDay, todayKey, StringComparison.Ordinal))
            {
                state.DbRole.LastModuleSyncDay = todayKey;
                state.DbRole.DailyActivity = 0;
                state.Dirty = true;

                // 2. 向客户端下发逻辑跨天通知包
                _sessionService.PushMessage(state.SessionId, new PlayerDayChangedPush
                {
                    NewLogicalDay = int.TryParse(todayKey.Replace("-", string.Empty), out var dayNum) ? dayNum : 0
                });
            }
        }
        return Task.FromResult(new PlayerHeartbeatAnswer { Ok = true });
    }

    /*
     功能：（Game.PlayerService -> Game.PlayerActor -> MongoDB）响应定时存盘广播，若角色处于脏状态且未在跨服迁出中则整档覆盖落库。
     */
    public async Task<PlayerSaveProfileAnswer> HandleSaveProfileAsync(PlayerActor playerActor, PlayerSaveProfileAsk saveAsk)
    {
        var state = playerActor.State;
        if (state is not null && (saveAsk.Force || state.Dirty) && !state.IsTransferringOut)
        {
            state.DbRole.UpdatedAt = DateTime.UtcNow;
            await GameDb.Global.DbRole.ReplaceAsync(state.DbRole);
            state.Dirty = false;
        }
        return new PlayerSaveProfileAnswer { Ok = true };
    }

    /*
     功能：（Game.AccountActor -> Game.PlayerActor -> Game.MapActor / Center）执行角色下线清理：移除在线索引，非切出时离开地图回写快照、强制落库并上报 Center 下线，最后销毁 Actor。
     */
    public async Task<PlayerOfflineAnswer> HandleOfflineAsync(PlayerActor playerActor, PlayerOfflineAsk offlineAsk)
    {
        var state = playerActor.State;
        if (state is not null)
        {
            // 1. 从本节点在线角色表中移除该角色
            _onlineRoleSectors.TryRemove(state.DbRole.RoleId, out _);
        _onlineInspectSnapshots.TryRemove(state.DbRole.RoleId, out _);

            // 2. 仅在非跨服迁出场景执行离图、落库与 Center 下线上报（切出流程已在迁出阶段完成）
            if (!offlineAsk.IsTransferOut && !state.IsTransferringOut)
            {
                if (state.CurrentMapInstanceId > 0L)
                {
                    var leaveAnswer = await _mapService.LeaveMapAsync(state.CurrentMapInstanceId, state.DbRole.RoleId);
                    if (leaveAnswer is { Ok: true })
                    {
                        ApplyLeaveSnapshot(state.DbRole, leaveAnswer);
                    }
                    state.CurrentMapInstanceId = 0L;
                }
                state.DbRole.UpdatedAt = DateTime.UtcNow;
                await GameDb.Global.DbRole.ReplaceAsync(state.DbRole);
                state.Dirty = false;

                _cluster.PostCenter((centerRpcClient, callOptions) =>
                    centerRpcClient.PlayerOfflineAsync(new CenterPlayerOfflineAsk
                    {
                        RoleId = state.DbRole.RoleId,
                        FromNodeId = NodeContext.NodeId.Id
                    }, callOptions));
            }
        }

        // 3. 销毁当前 PlayerActor
        playerActor.Close();
        return new PlayerOfflineAnswer { Ok = true };
    }

    /*
     功能：（Center / Game.MapActor -> Game.PlayerActor -> Game.SessionActor）将远端或场景发来的原始下行协议安全转发至玩家当前在线会话。
     */
    public Task<PlayerPushForwardAnswer> HandlePushForwardAsync(PlayerActor playerActor, PlayerPushForwardAsk forwardAsk)
    {
        var state = playerActor.State;
        if (state is not null && state.SessionId > 0L && !state.IsTransferringOut)
        {
            _sessionService.PushRaw(state.SessionId, forwardAsk.MsgId, forwardAsk.Body.ToByteArray());
        }
        return Task.FromResult(new PlayerPushForwardAnswer { Ok = true });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor / Game.SessionActor）处理玩家主动退回选角界面：离开当前地图回写快照、强制存盘、拉取本区服角色列表回包并销毁 PlayerActor。
     */
    public async Task HandleReturnToSelectRoleAsync(PlayerActor playerActor, ReturnToSelectRoleReq returnReq)
    {
        // 1. 若当前位于场景地图中，先离开地图并同步最新血蓝、坐标与持久化 Buff
        var state = playerActor.MustState();
        if (state.CurrentMapInstanceId > 0L)
        {
            var leaveAnswer = await _mapService.LeaveMapAsync(state.CurrentMapInstanceId, state.DbRole.RoleId);
            if (leaveAnswer is { Ok: true })
            {
                ApplyLeaveSnapshot(state.DbRole, leaveAnswer);
            }
            state.CurrentMapInstanceId = 0L;
        }

        // 2. 强制将角色主档落库并从本节点在线集合移除
        state.DbRole.UpdatedAt = DateTime.UtcNow;
        await GameDb.Global.DbRole.ReplaceAsync(state.DbRole);
        _onlineRoleSectors.TryRemove(state.DbRole.RoleId, out _);
        _onlineInspectSnapshots.TryRemove(state.DbRole.RoleId, out _);

        // 3. 查询本账号在当前区服下的全部角色摘要，推送退回选角应答并销毁 PlayerActor
        var roles = await GameDb.Global.DbRole.Raw
            .Find(role => role.AccountId == state.AccountId && role.SectorId == state.DbRole.SectorId && !role.Deleted)
            .ToListAsync();
        var response = new ReturnToSelectRoleResp { Code = ErrorCode.ErrOk };
        foreach (var dbRole in roles)
        {
            response.Roles.Add(_playerProtoManager.BuildRoleBrief(dbRole));
        }
        _sessionService.PushMessage(state.SessionId, response);
        playerActor.Close();
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor / 远端 Game / Game.SessionActor）执行单 MongoDB 极简直连切服迁出（离图落库 -> 标记 Transferring -> 远端 PrepareTransferIn -> 推 CrossTransferPush -> 原服销毁）。
     */
    public async Task ExecuteCrossTransferOutAsync(
        PlayerActor playerActor,
        int targetNodeId,
        int targetMapId,
        long targetMapInstanceId,
        int targetLineId,
        float spawnX,
        float spawnY,
        float spawnZ,
        string reservationToken,
        bool isCross)
    {
        var state = playerActor.MustState();
        if (state.IsTransferringOut)
        {
            return;
        }
        state.IsTransferringOut = true;

        // 1. 离开当前场景并导出最新血蓝、坐标与持久化 Buff
        if (state.CurrentMapInstanceId > 0L)
        {
            var leaveAnswer = await _mapService.LeaveMapAsync(state.CurrentMapInstanceId, state.DbRole.RoleId);
            if (leaveAnswer is { Ok: true })
            {
                ApplyLeaveSnapshot(state.DbRole, leaveAnswer);
            }
            state.CurrentMapInstanceId = 0L;
        }

        // 2. 更新 DbRole 状态标识并直接强制落库至共享单 MongoDB（零 JSON 快照 RPC）
        var nextEpoch = state.DbRole.TransferEpoch + 1L;
        state.DbRole.TransferEpoch = nextEpoch;
        state.DbRole.CurrentNodeId = targetNodeId;
        state.DbRole.MapId = targetMapId;
        state.DbRole.PosX = spawnX;
        state.DbRole.PosY = spawnY;
        state.DbRole.PosZ = spawnZ;
        state.DbRole.PendingMapTarget = new PendingMapTargetDoc
        {
            TargetNodeId = targetNodeId,
            TargetMapId = targetMapId,
            TargetMapInstanceId = targetMapInstanceId,
            TargetLineId = targetLineId,
            SpawnX = spawnX,
            SpawnY = spawnY,
            SpawnZ = spawnZ,
            IsReturnHome = !isCross
        };
        state.DbRole.UpdatedAt = DateTime.UtcNow;
        await GameDb.Global.DbRole.ReplaceAsync(state.DbRole);
        state.Dirty = false;

        // 3. 原子标记 DbAccount 为 Transferring（30s 超时自愈）
        var accountFilter = Builders<DbAccount>.Filter.Eq(account => account.AccountId, state.AccountId);
        var accountUpdate = Builders<DbAccount>.Update
            .Set(account => account.TransferState, DbAccount.TransferStateTransferring)
            .Set(account => account.TargetNodeId, targetNodeId)
            .Set(account => account.TransferEpoch, nextEpoch)
            .Set(account => account.TransferExpireAt, DateTime.UtcNow.AddSeconds(30));
        await GameDb.Global.DbAccount.Raw.UpdateOneAsync(accountFilter, accountUpdate);

        // 4. 通知目标服登记轻量 PendingTransfer 并签发一次性 transferToken
        var prepareAnswer = await _cluster.CallGameAsync(targetNodeId, (gameRpcClient, callOptions) =>
            gameRpcClient.PrepareTransferInAsync(new GamePrepareTransferInAsk
            {
                AccountId = state.AccountId,
                LoginName = state.LoginName,
                RoleId = state.DbRole.RoleId,
                SectorId = state.DbRole.SectorId,
                TransferEpoch = nextEpoch,
                TargetMapId = targetMapId,
                TargetMapInstanceId = targetMapInstanceId,
                TargetLineId = targetLineId,
                SpawnX = spawnX,
                SpawnY = spawnY,
                SpawnZ = spawnZ,
                ReservationToken = reservationToken
            }, callOptions));

        if (prepareAnswer is not { Ok: true })
        {
            state.IsTransferringOut = false;
            return;
        }

        // 5. 标记 Session 为切服迁出并推送 CrossTransferPush，原服销毁 PlayerActor（不发 Center.Offline）
        _sessionService.MarkTransferringOut(state.SessionId);
        _sessionService.PushMessage(state.SessionId, new CrossTransferPush
        {
            TargetWsUrl = prepareAnswer.TargetWsUrl,
            TransferToken = prepareAnswer.TransferToken,
            RoleId = state.DbRole.RoleId,
            TargetNodeId = targetNodeId,
            TargetMapId = targetMapId,
            TargetLineId = targetLineId,
            IsCross = isCross
        });

        _onlineRoleSectors.TryRemove(state.DbRole.RoleId, out _);
        _onlineInspectSnapshots.TryRemove(state.DbRole.RoleId, out _);
        playerActor.Close();
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor -> Game.SessionActor）结算击杀怪物奖励，累计击杀数、发放金币与经验、检查成就并广播击杀事件。
     */
    public async Task<PlayerKillMonsterRewardAnswer> HandleKillMonsterRewardAsync(PlayerActor playerActor, PlayerKillMonsterRewardAsk rewardAsk)
    {
        // 1. 校验玩家状态并累加击杀计数、金币与日常活跃度
        var state = playerActor.State;
        if (state is null)
        {
            return new PlayerKillMonsterRewardAnswer { Ok = false };
        }
        var role = state.DbRole;
        role.TotalKills++;
        AddCurrency(role, CurrencyType.CurrencyGold, rewardAsk.GoldReward);
        role.DailyActivity = Math.Min(100, role.DailyActivity + 5);

        // 2. 发放经验并检查累计击杀成就条件
        await AddExperienceAsync(playerActor, rewardAsk.ExpReward);
        if (role.TotalKills >= 10 && !role.Achievements.ContainsKey("703"))
        {
            role.Achievements["703"] = 1;
        }

        // 3. 发布击杀怪物事件、同步货币与红点并标脏
        await _eventService.PublishAsync(new PlayerMonsterKilledEvent(playerActor, rewardAsk.MonsterId));
        PushCurrencyUpdate(state);
        PushRedPoints(state);
        state.Dirty = true;
        return new PlayerKillMonsterRewardAnswer { Ok = true };
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor -> Game.SessionActor）处理场景拾取地面掉落物品回调，将物品发放入背包并标脏。
     */
    public async Task<PlayerPickDropItemAnswer> HandlePickDropItemAsync(PlayerActor playerActor, PlayerPickDropItemAsk pickAsk)
    {
        var state = playerActor.State;
        if (state is null)
        {
            return new PlayerPickDropItemAnswer { Ok = false };
        }
        await AddItemToBagAsync(state, pickAsk.ItemId, Math.Max(1, pickAsk.Count), bound: false);
        state.Dirty = true;
        return new PlayerPickDropItemAnswer { Ok = true };
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor -> Game.SessionActor）结算副本或无尽爬塔通关奖励，发放金币、经验与道具，刷新爬塔最高层与排行榜并发布通关事件。
     */
    public async Task<PlayerDungeonClearRewardAnswer> HandleDungeonClearRewardAsync(PlayerActor playerActor, PlayerDungeonClearRewardAsk rewardAsk)
    {
        // 1. 校验状态并发放副本通关金币、经验与全部掉落奖励道具
        var state = playerActor.State;
        if (state is null)
        {
            return new PlayerDungeonClearRewardAnswer { Ok = false };
        }
        var role = state.DbRole;
        AddCurrency(role, CurrencyType.CurrencyGold, rewardAsk.GoldReward);
        await AddExperienceAsync(playerActor, rewardAsk.ExpReward);
        foreach (var reward in rewardAsk.Rewards)
        {
            await AddItemToBagAsync(state, reward.Key, (int)Math.Max(1L, reward.Value), bound: false);
        }

        // 2. 更新爬塔最高层记录与日常活跃度
        if (rewardAsk.TowerFloor > role.TowerMaxFloor)
        {
            role.TowerMaxFloor = rewardAsk.TowerFloor;
        }
        role.DailyActivity = Math.Min(100, role.DailyActivity + 20);

        // 3. 发布副本通关事件、刷新排行榜、同步货币红点并标脏
        await _eventService.PublishAsync(new PlayerDungeonClearedEvent(playerActor, rewardAsk.DungeonId));
        await SyncRoleRanksAsync(role);
        PushCurrencyUpdate(state);
        PushRedPoints(state);
        state.Dirty = true;
        return new PlayerDungeonClearRewardAnswer { Ok = true };
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor -> Game.SessionActor）结算竞技场对局胜负，更新竞技场积分、发放荣誉币、下发结算面板并刷新排行榜。
     */
    public async Task<PlayerArenaSettleAnswer> HandleArenaSettleAsync(PlayerActor playerActor, PlayerArenaSettleAsk settleAsk)
    {
        // 1. 校验状态并按胜负计算竞技场积分增减与荣誉币奖励
        var state = playerActor.State;
        if (state is null)
        {
            return new PlayerArenaSettleAnswer { Ok = false };
        }
        var role = state.DbRole;
        var delta = settleAsk.Victory ? 25 : -15;
        role.ArenaScore = Math.Max(0, role.ArenaScore + delta);
        var honorGain = settleAsk.Victory ? 120 : 40;
        AddCurrency(role, CurrencyType.CurrencyHonor, honorGain);

        // 2. 向客户端推送竞技场结算通知 ArenaSettlePush
        _sessionService.PushMessage(state.SessionId, new ArenaSettlePush
        {
            MatchMode = settleAsk.DungeonType == 5 ? (int)MatchMode.Arena3V3 : (int)MatchMode.Arena1V1,
            Victory = settleAsk.Victory,
            ScoreDelta = delta,
            NewScore = role.ArenaScore,
            HonorReward = honorGain
        });

        // 3. 同步竞技场排行榜与货币状态并标脏
        await SyncRoleRanksAsync(role);
        PushCurrencyUpdate(state);
        state.Dirty = true;
        return new PlayerArenaSettleAnswer { Ok = true };
    }

    /*
     功能：（Game.PlayerActor 邮箱内）增加角色经验并循环结算连续升级、天赋点增长与等级成就，升级后触发属性重算、升级事件与排行榜同步。
     */
    public async Task AddExperienceAsync(PlayerActor playerActor, long expGain)
    {
        if (expGain <= 0L)
        {
            return;
        }

        // 1. 累加角色经验值并按等级配置表循环判定是否升级（最高 60 级）
        var state = playerActor.MustState();
        var role = state.DbRole;
        role.Exp += expGain;
        var leveledUp = false;

        while (role.Level < 60)
        {
            var levelCfg = _mmoConfigModule.Tables.TbRoleLevelConfig.DataList.LastOrDefault(item => item.Level <= role.Level);
            var needExp = levelCfg is not null ? levelCfg.NeedExp : role.Level * 500L;
            if (role.Exp < needExp)
            {
                break;
            }
            role.Exp -= needExp;
            role.Level++;
            role.TalentPoints += levelCfg?.TalentPointGain ?? 1;
            leveledUp = true;
            if (role.Level >= 5 && !role.Achievements.ContainsKey("702"))
            {
                role.Achievements["702"] = 1;
            }
        }

        // 2. 若发生等级提升，重算并向场景同步属性、广播升级事件及刷新排行榜
        if (leveledUp)
        {
            await RecalculateAndSyncAttrsAsync(playerActor);
            await _eventService.PublishAsync(new PlayerLevelUpEvent(playerActor, role.Level));
            await SyncRoleRanksAsync(role);
        }
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor / Redis）重算角色全量基础属性快照，若在场景内则同步至 MapActor，并刷新排行榜数据。
     */
    public async Task RecalculateAndSyncAttrsAsync(PlayerActor playerActor)
    {
        // 1. 调用 PlayerAttrManager 重算全量基础属性与综合战力并标脏
        var state = playerActor.MustState();
        state.BaseAttrsSnapshot = _attrManager.RecalculateBaseAttrs(state.DbRole);
        state.Dirty = true;
        RefreshOnlineInspectSnapshot(state.DbRole);

        // 2. 若玩家当前位于 3D 场景中，异步推送最新属性快照给 MapActor 刷新战斗数值
        if (state.CurrentMapInstanceId > 0L)
        {
            _mapService.PostSyncAttrs(state.CurrentMapInstanceId, state.DbRole.RoleId, state.BaseAttrsSnapshot);
        }

        // 3. 同步最新战力与等级至多维排行榜 Redis
        await SyncRoleRanksAsync(state.DbRole);
    }

    /*
     功能：（Game.PlayerActor -> Game.SessionActor）将指定道具加入角色背包（可堆叠道具优先合并，否则分配全局 Uid 新建格位）并下发 BagUpdatePush。
     */
    public async Task<ItemDoc?> AddItemToBagAsync(PlayerActorState state, int itemId, int count, bool bound)
    {
        // 1. 校验道具参数并读取道具与装备配置
        if (itemId <= 0 || count <= 0)
        {
            return null;
        }
        var itemCfg = _mmoConfigModule.Tables.TbItemConfig.GetOrDefault(itemId);
        var maxStack = itemCfg?.MaxStack ?? 99;
        var quality = itemCfg?.Quality ?? 1;
        var equipCfg = _mmoConfigModule.Tables.TbEquipConfig.GetOrDefault(itemId);

        // 2. 可堆叠道具优先寻找绑定状态一致且未满堆叠的已有格位合并
        ItemDoc? changedDoc = null;
        if (maxStack > 1)
        {
            var existing = state.DbRole.BagItems.FirstOrDefault(item => item.ItemId == itemId && item.Bound == bound && item.Count < maxStack);
            if (existing is not null)
            {
                existing.Count = Math.Min(maxStack, existing.Count + count);
                changedDoc = existing;
            }
        }

        // 3. 无法堆叠或无空余堆叠格时生成新道具实例写入背包
        if (changedDoc is null)
        {
            changedDoc = new ItemDoc
            {
                Uid = await _idService.NextItemUidAsync(),
                ItemId = itemId,
                Count = count,
                Bound = bound,
                BagSlot = state.DbRole.BagItems.Count,
                Quality = quality,
                Score = equipCfg?.Score ?? 0
            };
            state.DbRole.BagItems.Add(changedDoc);
        }

        // 4. 向客户端推送背包增量更新包并标脏
        var push = new BagUpdatePush();
        push.ChangedItems.Add(_playerProtoManager.BuildItemProto(changedDoc));
        _sessionService.PushMessage(state.SessionId, push);
        state.Dirty = true;
        return changedDoc;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）查询角色指定货币类型的当前持有余额。
     */
    public long GetCurrency(DbRole dbRole, CurrencyType currencyType)
    {
        var currencyKey = ((int)currencyType).ToString();
        return dbRole.Currencies.TryGetValue(currencyKey, out var balance) ? balance : 0L;
    }

    /*
     功能：（Game.PlayerActor / Game.AccountActor 邮箱内）增减角色指定货币余额并保证不低于 0。
     */
    public long AddCurrency(DbRole dbRole, CurrencyType currencyType, long deltaAmount)
    {
        var currencyKey = ((int)currencyType).ToString();
        var nextAmount = Math.Max(0L, GetCurrency(dbRole, currencyType) + deltaAmount);
        dbRole.Currencies[currencyKey] = nextAmount;
        return nextAmount;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验余额并原子扣除指定货币数量，余额不足时返回 false。
     */
    public bool TrySpendCurrency(DbRole dbRole, CurrencyType currencyType, long costAmount)
    {
        if (costAmount <= 0L)
        {
            return true;
        }
        var currentAmount = GetCurrency(dbRole, currencyType);
        if (currentAmount < costAmount)
        {
            return false;
        }
        dbRole.Currencies[((int)currencyType).ToString()] = currentAmount - costAmount;
        return true;
    }

    /*
     功能：（Game.PlayerActor -> Game.SessionActor）组装全量货币余额并推送 CurrencyUpdatePush 给客户端。
     */
    public void PushCurrencyUpdate(PlayerActorState state)
    {
        // 1. 遍历角色货币字典拼装下行同步包
        var push = new CurrencyUpdatePush();
        foreach (var pair in state.DbRole.Currencies)
        {
            if (int.TryParse(pair.Key, out var currencyType))
            {
                push.Currencies.Add(new CurrencyEntry { CurrencyType = currencyType, Amount = pair.Value });
            }
        }

        // 2. 通过 SessionService 下发货币更新
        _sessionService.PushMessage(state.SessionId, push);
    }

    /*
     功能：（Game.PlayerActor -> Game.SessionActor）统计可领奖任务、可领成就、每日签到与未分配天赋点红点并下发 RedPointSyncPush。
     */
    public void PushRedPoints(PlayerActorState state)
    {
        // 1. 分别统计 4 类红点计数（1=任务、2=成就、3=签到、4=天赋点）
        var role = state.DbRole;
        var push = new RedPointSyncPush();
        push.RedPoints.Add(new IntPair { Key = 1, Value = role.Quests.Count(quest => quest.State == 2) });
        push.RedPoints.Add(new IntPair { Key = 2, Value = role.Achievements.Values.Count(status => status == 1) });
        push.RedPoints.Add(new IntPair { Key = 3, Value = string.Equals(role.LastSignInDay, GameClock.Global.CurrentDayKey(), StringComparison.Ordinal) ? 0 : 1 });
        push.RedPoints.Add(new IntPair { Key = 4, Value = role.TalentPoints });

        // 2. 下发红点汇总协议至客户端
        _sessionService.PushMessage(state.SessionId, push);
    }

    /*
     功能：（Game.PlayerActor -> Redis）刷新角色排行榜元数据，并同步更新战力、等级、爬塔、竞技场与跨服战力五大榜单分数。
     */
    public async Task SyncRoleRanksAsync(DbRole role)
    {
        // 1. 更新 Redis 中的排行榜玩家展示元数据（昵称、职业、等级、区服）
        await _rankRedisManager.UpdateMetaAsync(new RankPlayerMeta
        {
            TargetId = role.RoleId,
            SectorId = role.SectorId,
            Name = role.Name,
            Profession = role.Profession,
            Level = role.Level
        });

        // 2. 依次刷新本服战力、等级、无尽爬塔、竞技场与全服战力榜单分数
        await UpdateSingleRankAsync((int)RankType.Power, role.SectorId, role.RoleId, role.CombatPower);
        await UpdateSingleRankAsync((int)RankType.Level, role.SectorId, role.RoleId, role.Level);
        if (role.TowerMaxFloor > 0)
        {
            await UpdateSingleRankAsync((int)RankType.Tower, role.SectorId, role.RoleId, role.TowerMaxFloor);
        }
        await UpdateSingleRankAsync((int)RankType.Arena, role.SectorId, role.RoleId, role.ArenaScore);
        await UpdateSingleRankAsync((int)RankType.CrossPower, role.SectorId, role.RoleId, role.CombatPower);
    }

    /*
     功能：（Game.PlayerActor -> Redis）按排行榜配置解析对应 Redis Key 并写入单个榜单分数。
     */
    private async Task UpdateSingleRankAsync(int rankId, int sectorId, long targetId, long score)
    {
        var rankCfg = _rankConfigModule.GetById(rankId);
        if (rankCfg is null)
        {
            return;
        }
        var redisKey = _rankConfigModule.ResolveRedisKey(rankCfg, sectorId);
        await _rankRedisManager.UpdateRankScoreAsync(redisKey, targetId, score);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）将离开地图时 MapActor 导出的最新坐标、朝向、血蓝与持久化 Buff 列表回写至 DbRole。
     */
    private static void ApplyLeaveSnapshot(DbRole role, MapPlayerLeaveAnswer leaveAnswer)
    {
        role.PosX = leaveAnswer.PosX;
        role.PosY = leaveAnswer.PosY;
        role.PosZ = leaveAnswer.PosZ;
        role.Yaw = leaveAnswer.Yaw;
        role.Hp = Math.Max(1, leaveAnswer.Hp);
        role.Mp = Math.Max(0, leaveAnswer.Mp);
        role.SavedBuffIds = leaveAnswer.SavedBuffIds.ToList();
    }

    /*
     功能：（Game.PlayerManager 内部）依据角色当前内存态刷新在线观摩快照，供场景观摩零查库无锁读取。
     */
    private void RefreshOnlineInspectSnapshot(DbRole dbRole)
    {
        var inspectSnapshot = new MapInspectPlayerResp
        {
            Code = ErrorCode.ErrOk,
            Brief = _playerProtoManager.BuildRoleBrief(dbRole),
            GuildName = dbRole.GuildName,
            TitleId = dbRole.TitleId
        };
        foreach (var equipSlot in dbRole.EquipSlots)
        {
            inspectSnapshot.Equips.Add(_playerProtoManager.BuildEquipSlotProto(equipSlot));
        }
        _onlineInspectSnapshots[dbRole.RoleId] = inspectSnapshot;
    }

    /*
     功能：（Game 并发只读上下文 -> PlayerManager）无锁读取同节点在线角色观摩快照副本。
     */
    public MapInspectPlayerResp? TryGetOnlineInspectSnapshot(long targetRoleId)
    {
        return _onlineInspectSnapshots.TryGetValue(targetRoleId, out var inspectSnapshot)
            ? inspectSnapshot.Clone()
            : null;
    }
}
