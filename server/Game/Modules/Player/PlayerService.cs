using Common.Actor;
using Common.Context;
using Common.Db;
using Common.Db.Model;
using Common.Di;
using Common.Proto;
using Common.Rpc;
using Common.Service;
using Game.Modules.Player.Actor;
using Game.Modules.Player.Manager;
using Game.Modules.Session;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Game.Modules.Player;

/*
 功能：Player 领域对外唯一服务入口，负责封装对 Game.PlayerActor 的全部投递/调用、跨服切出编排以及下层 PlayerManager / PlayerProtoManager 的业务委托。
 */
public sealed class PlayerService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private PlayerManager _playerManager = null!;
    [Inject] private PlayerProtoManager _playerProtoManager = null!;
    [Inject] private SessionService _sessionService = null!;
    [Inject] private Cluster _cluster = null!;

    private CancellationTokenSource? _saveTimerCancellationSource;

    /*
     功能：（GameStart / DaemonRpcImpl -> Game.PlayerService）读取本节点当前在线角色总数。
     */
    public int OnlinePlayerCount
    {
        get
        {
            return _playerManager.OnlinePlayerCount;
        }
    }

    /*
     功能：（GameStart -> Game.PlayerService -> Game.PlayerActor）启动 5 分钟周期的在线角色脏数据定时存盘广播任务。
     */
    public Task OnAfterInitAsync()
    {
        // 1. 初始化后台定时任务取消令牌源
        _saveTimerCancellationSource = new CancellationTokenSource();
        var cancellationToken = _saveTimerCancellationSource.Token;

        // 2. 启动 5 分钟定时循环，向本节点全部存活 PlayerActor 广播脏存盘消息
        _ = Task.Run(async () =>
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromMinutes(5), cancellationToken);
                    _actorManager.BroadcastProto<PlayerActorId, PlayerActorState, PlayerSaveProfileAsk>(
                        new PlayerSaveProfileAsk { Force = false });
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }, cancellationToken);
        return Task.CompletedTask;
    }

    /*
     功能：（GameStart -> Game.PlayerService）优雅停服时停止在线角色定时存盘后台任务。
     */
    public Task OnShutdownAsync()
    {
        _saveTimerCancellationSource?.Cancel();
        return Task.CompletedTask;
    }

    /*
     功能：（Game.AccountActor -> Game.PlayerActor）同步拉起目标 PlayerActor 并从共享单 MongoDB 加载角色主档进入游戏。
     */
    public Task<PlayerEnterGameAnswer?> EnterGameAsync(PlayerEnterGameAsk enterAsk)
    {
        return _actorManager.CallProtoAsync<PlayerActorId, PlayerActorState, PlayerEnterGameAsk, PlayerEnterGameAnswer>(
            new PlayerActorId(enterAsk.RoleId),
            enterAsk);
    }

    /*
     功能：（Game.SessionActor / Game.AccountActor -> Game.PlayerActor）将 Player 阶段客户端上行 Protobuf 消息直投至目标 PlayerActor 邮箱。
     */
    public void PostClientMsg(long roleId, long sessionId, int msgId, byte[] bodyBytes)
    {
        _actorManager.PostProto<PlayerActorId, PlayerActorState, PlayerClientMsgAsk>(
            new PlayerActorId(roleId),
            new PlayerClientMsgAsk
            {
                SessionId = sessionId,
                MsgId = msgId,
                Body = ByteString.CopyFrom(bodyBytes)
            });
    }

    /*
     功能：（Game.SessionActor / Game.AccountActor -> Game.PlayerActor）向目标 PlayerActor 投递心跳保活消息以驱动逻辑跨天检测。
     */
    public void PostHeartbeat(long roleId, long sessionId)
    {
        _actorManager.PostProto<PlayerActorId, PlayerActorState, PlayerHeartbeatAsk>(
            new PlayerActorId(roleId),
            new PlayerHeartbeatAsk { SessionId = sessionId });
    }

    /*
     功能：（Game.AccountActor -> Game.PlayerActor）通知目标 PlayerActor 执行离图结算、强制落库、上报 Center 下线并销毁 Actor。
     */
    public Task<PlayerOfflineAnswer?> OfflineAsync(long roleId, bool isTransferOut, string reason)
    {
        return _actorManager.CallProtoAsync<PlayerActorId, PlayerActorState, PlayerOfflineAsk, PlayerOfflineAnswer>(
            new PlayerActorId(roleId),
            new PlayerOfflineAsk { IsTransferOut = isTransferOut, Reason = reason });
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor）序列化地图或业务推送 Protobuf 消息并定向投递给指定角色 PlayerActor 转发至客户端。
     */
    public void PostPushToRole(long roleId, IMessage pushMessage)
    {
        // 1. 解析下行消息协议号
        var msgId = (int)ClientMessageRegistry.ResolveMsgId(pushMessage);

        // 2. 序列化消息体并投递原始字节至目标 PlayerActor
        PostPushRawToRole(roleId, msgId, pushMessage.ToByteArray());
    }

    /*
     功能：（Center / Game.MapActor -> Game.PlayerActor）向指定角色 PlayerActor 投递待转发的原始下行协议字节。
     */
    public void PostPushRawToRole(long roleId, int msgId, byte[] bodyBytes)
    {
        _actorManager.PostProto<PlayerActorId, PlayerActorState, PlayerPushForwardAsk>(
            new PlayerActorId(roleId),
            new PlayerPushForwardAsk { MsgId = msgId, Body = ByteString.CopyFrom(bodyBytes) });
    }

    /*
     功能：（Center / GameStart -> Game.PlayerActor）按区服过滤条件向本节点全部在线角色批量投递原始下行广播消息。
     */
    public int BroadcastRawToOnline(int sectorFilter, int msgId, byte[] bodyBytes)
    {
        // 1. 从 PlayerManager 查询符合区服过滤条件的在线角色列表
        var roleIds = _playerManager.GetOnlineRoleIds(sectorFilter);

        // 2. 逐一投递原始下行协议至每个在线角色的 PlayerActor
        foreach (var roleId in roleIds)
        {
            PostPushRawToRole(roleId, msgId, bodyBytes);
        }
        return roleIds.Count;
    }

    /*
     功能：（Center -> GameRpcImpl -> Game.PlayerActor）先转发附带通知包（如匹配成功），再向目标 PlayerActor 投递跨服直连迁出指令。
     */
    public void PostStartCrossTransfer(GameNotifyCrossTransferAsk notifyAsk)
    {
        // 1. 如附带客户端通知协议（如 MatchFoundPush），先转发给玩家客户端
        if (notifyAsk.NotifyMsgId > 0 && !notifyAsk.NotifyBody.IsEmpty)
        {
            PostPushRawToRole(notifyAsk.RoleId, notifyAsk.NotifyMsgId, notifyAsk.NotifyBody.ToByteArray());
        }

        // 2. 向目标 PlayerActor 投递跨服迁出指令启动切服流程
        _actorManager.PostProto<PlayerActorId, PlayerActorState, PlayerStartCrossTransferAsk>(
            new PlayerActorId(notifyAsk.RoleId),
            new PlayerStartCrossTransferAsk
            {
                TargetNodeId = notifyAsk.TargetNodeId,
                TargetMapId = notifyAsk.TargetMapId,
                TargetMapInstanceId = notifyAsk.TargetMapInstanceId,
                TargetLineId = notifyAsk.TargetLineId,
                SpawnX = notifyAsk.SpawnX,
                SpawnY = notifyAsk.SpawnY,
                SpawnZ = notifyAsk.SpawnZ,
                ReservationToken = notifyAsk.ReservationToken,
                IsCross = true
            });
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor）投递击杀怪物后的经验、金币与任务/成就回调消息。
     */
    public void PostKillMonsterReward(long roleId, PlayerKillMonsterRewardAsk rewardAsk)
    {
        _actorManager.PostProto<PlayerActorId, PlayerActorState, PlayerKillMonsterRewardAsk>(new PlayerActorId(roleId), rewardAsk);
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor）投递场景拾取地面掉落道具后的背包入袋回调消息。
     */
    public void PostPickDropItem(long roleId, PlayerPickDropItemAsk pickAsk)
    {
        _actorManager.PostProto<PlayerActorId, PlayerActorState, PlayerPickDropItemAsk>(new PlayerActorId(roleId), pickAsk);
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor）投递副本或爬塔通关后的结算奖励与层数刷新回调消息。
     */
    public void PostDungeonClearReward(long roleId, PlayerDungeonClearRewardAsk rewardAsk)
    {
        _actorManager.PostProto<PlayerActorId, PlayerActorState, PlayerDungeonClearRewardAsk>(new PlayerActorId(roleId), rewardAsk);
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor）投递竞技场 1v1/3v3 结算积分与荣誉币奖励回调消息。
     */
    public void PostArenaSettle(long roleId, PlayerArenaSettleAsk settleAsk)
    {
        _actorManager.PostProto<PlayerActorId, PlayerActorState, PlayerArenaSettleAsk>(new PlayerActorId(roleId), settleAsk);
    }

    /*
     功能：（Game.PlayerActor -> Game.SessionActor）向当前玩家关联的 SessionActor 推送下行 Protobuf 消息。
     */
    public void PushToPlayer(PlayerActorState state, IMessage protoMessage)
    {
        _sessionService.PushMessage(state.SessionId, protoMessage);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）根据角色当前主档与属性快照组装进图请求 MapPlayerJoinAsk。
     */
    public MapPlayerJoinAsk BuildMapPlayerJoinAsk(PlayerActorState state)
    {
        // 1. 读取角色主档与当前出战宠物，填充基础实体外观与坐标信息
        var role = state.DbRole;
        var deployedPet = role.Pets.FirstOrDefault(pet => pet.Deployed);
        var joinAsk = new MapPlayerJoinAsk
        {
            RoleId = role.RoleId,
            SectorId = role.SectorId,
            Name = role.Name,
            Profession = role.Profession,
            Level = role.Level,
            GuildId = role.GuildId,
            TeamId = state.TeamId,
            PkMode = role.PkMode,
            EvilValue = role.EvilValue,
            PosX = role.PosX,
            PosY = role.PosY,
            PosZ = role.PosZ,
            Yaw = role.Yaw,
            Hp = role.Hp,
            Mp = role.Mp,
            TitleId = role.TitleId,
            FashionId = role.FashionId,
            WingLevel = role.WingLevel,
            MountId = role.MountId,
            Mounted = role.Mounted,
            DeployedPetId = deployedPet?.PetId ?? 0,
            DeployedPetLevel = deployedPet?.Level ?? 1
        };

        // 2. 追加全量基础战斗属性快照、已学会技能列表与跨场景持久化 Buff
        foreach (var pair in state.BaseAttrsSnapshot)
        {
            joinAsk.BaseAttrs.Add(new IntPair { Key = pair.Key, Value = pair.Value });
        }
        foreach (var skill in role.Skills)
        {
            joinAsk.Skills.Add(_playerProtoManager.BuildSkillSlotProto(skill));
        }
        joinAsk.SavedBuffIds.AddRange(role.SavedBuffIds);
        return joinAsk;
    }

    /*
     功能：（Game.PlayerActor -> Center）异步向 Center 上报角色当前所在节点、等级、战力、地图分线与公会变更。
     */
    public void NotifyCenterPlayerUpdate(PlayerActorState state)
    {
        var role = state.DbRole;
        _cluster.PostCenter((centerRpcClient, callOptions) =>
            centerRpcClient.PlayerUpdateAsync(new CenterPlayerUpdateAsk
            {
                RoleId = role.RoleId,
                CurrentNodeId = NodeContext.NodeId.Id,
                Level = role.Level,
                CombatPower = role.CombatPower,
                MapId = role.MapId,
                LineId = state.CurrentLineId,
                GuildId = role.GuildId
            }, callOptions));
    }

    /*
     功能：（Game.AccountActor -> Game.PlayerActor）邮箱内处理角色进游戏加载与登录下发编排。
     */
    public Task<PlayerEnterGameAnswer> HandleEnterGameAsync(PlayerActor playerActor, PlayerEnterGameAsk enterAsk, bool spawning)
    {
        return _playerManager.HandleEnterGameAsync(playerActor, enterAsk);
    }

    /*
     功能：（Game.SessionActor / Game.AccountActor -> Game.PlayerActor）邮箱内处理 Player 阶段客户端上行请求分发。
     */
    public Task<PlayerClientMsgAnswer> HandleClientMsgAsync(PlayerActor playerActor, PlayerClientMsgAsk ask)
    {
        return _playerManager.HandleClientMsgAsync(playerActor, ask);
    }

    /*
     功能：（Game.SessionActor -> Game.PlayerActor）邮箱内处理角色心跳保活与逻辑跨天检测。
     */
    public Task<PlayerHeartbeatAnswer> HandleHeartbeatAsync(PlayerActor playerActor, PlayerHeartbeatAsk ask)
    {
        return _playerManager.HandleHeartbeatAsync(playerActor, ask);
    }

    /*
     功能：（Game.PlayerService -> Game.PlayerActor）邮箱内处理定时脏数据落库请求。
     */
    public Task<PlayerSaveProfileAnswer> HandleSaveProfileAsync(PlayerActor playerActor, PlayerSaveProfileAsk ask)
    {
        return _playerManager.HandleSaveProfileAsync(playerActor, ask);
    }

    /*
     功能：（Game.AccountActor -> Game.PlayerActor）邮箱内处理角色下线离图、强制落库与 Center 下线上报。
     */
    public Task<PlayerOfflineAnswer> HandleOfflineAsync(PlayerActor playerActor, PlayerOfflineAsk ask)
    {
        return _playerManager.HandleOfflineAsync(playerActor, ask);
    }

    /*
     功能：（Center / Game.MapActor -> Game.PlayerActor -> Game.SessionActor）邮箱内将原始下行协议转发至玩家当前会话。
     */
    public Task<PlayerPushForwardAnswer> HandlePushForwardAsync(PlayerActor playerActor, PlayerPushForwardAsk ask)
    {
        return _playerManager.HandlePushForwardAsync(playerActor, ask);
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor）邮箱内处理击杀怪物奖励、成就与事件广播。
     */
    public Task<PlayerKillMonsterRewardAnswer> HandleKillMonsterRewardAsync(PlayerActor playerActor, PlayerKillMonsterRewardAsk rewardAsk)
    {
        return _playerManager.HandleKillMonsterRewardAsync(playerActor, rewardAsk);
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor）邮箱内处理地面掉落道具拾取入包。
     */
    public Task<PlayerPickDropItemAnswer> HandlePickDropItemAsync(PlayerActor playerActor, PlayerPickDropItemAsk pickAsk)
    {
        return _playerManager.HandlePickDropItemAsync(playerActor, pickAsk);
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor）邮箱内处理副本与爬塔通关结算奖励。
     */
    public Task<PlayerDungeonClearRewardAnswer> HandleDungeonClearRewardAsync(PlayerActor playerActor, PlayerDungeonClearRewardAsk rewardAsk)
    {
        return _playerManager.HandleDungeonClearRewardAsync(playerActor, rewardAsk);
    }

    /*
     功能：（Game.MapActor -> Game.PlayerActor）邮箱内处理竞技场胜负积分与荣誉奖励结算。
     */
    public Task<PlayerArenaSettleAnswer> HandleArenaSettleAsync(PlayerActor playerActor, PlayerArenaSettleAsk settleAsk)
    {
        return _playerManager.HandleArenaSettleAsync(playerActor, settleAsk);
    }

    /*
     功能：（Center -> GameRpcImpl -> Game.PlayerActor）邮箱内响应跨服切出调度指令并执行直连切服迁出。
     */
    public async Task<PlayerStartCrossTransferAnswer> HandleStartCrossTransferAsync(PlayerActor playerActor, PlayerStartCrossTransferAsk ask)
    {
        // 1. 委托 PlayerManager 执行单 MongoDB 极简直连切服迁出流程
        await _playerManager.ExecuteCrossTransferOutAsync(
            playerActor,
            ask.TargetNodeId,
            ask.TargetMapId,
            ask.TargetMapInstanceId,
            ask.TargetLineId,
            ask.SpawnX,
            ask.SpawnY,
            ask.SpawnZ,
            ask.ReservationToken,
            ask.IsCross);

        // 2. 返回切服启动成功确认
        return new PlayerStartCrossTransferAnswer { Ok = true };
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor / Game.SessionActor）处理玩家主动退回选角界面的离图、存盘与角色列表下发。
     */
    public Task HandleReturnToSelectRoleAsync(PlayerActor playerActor, ReturnToSelectRoleReq req)
    {
        return _playerManager.HandleReturnToSelectRoleAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor / 远端 Game / Game.SessionActor）执行单 MongoDB 极简直连切服迁出流程。
     */
    public Task ExecuteCrossTransferOutAsync(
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
        return _playerManager.ExecuteCrossTransferOutAsync(
            playerActor,
            targetNodeId,
            targetMapId,
            targetMapInstanceId,
            targetLineId,
            spawnX,
            spawnY,
            spawnZ,
            reservationToken,
            isCross);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）为角色增加经验并触发连续升级、属性重算、事件与排行榜同步。
     */
    public Task AddExperienceAsync(PlayerActor playerActor, long expGain)
    {
        return _playerManager.AddExperienceAsync(playerActor, expGain);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）重算角色基础战斗属性与战力，向所在 MapActor 同步属性并刷新排行榜。
     */
    public Task RecalculateAndSyncAttrsAsync(PlayerActor playerActor)
    {
        return _playerManager.RecalculateAndSyncAttrsAsync(playerActor);
    }

    /*
     功能：（Game.PlayerActor -> Game.SessionActor）向角色背包发放指定道具（自动堆叠或新建格位）并下发 BagUpdatePush。
     */
    public Task<ItemDoc?> AddItemToBagAsync(PlayerActorState state, int itemId, int count, bool bound)
    {
        return _playerManager.AddItemToBagAsync(state, itemId, count, bound);
    }

    /*
     功能：（Game.PlayerActor -> Game.SessionActor）推送全量货币余额同步包 CurrencyUpdatePush。
     */
    public void PushCurrencyUpdate(PlayerActorState state)
    {
        _playerManager.PushCurrencyUpdate(state);
    }

    /*
     功能：（Game.PlayerActor -> Game.SessionActor）汇总任务、成就、签到与天赋点红点并下发 RedPointSyncPush。
     */
    public void PushRedPoints(PlayerActorState state)
    {
        _playerManager.PushRedPoints(state);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）查询指定货币类型的当前余额。
     */
    public long GetCurrency(DbRole dbRole, CurrencyType currencyType)
    {
        return _playerManager.GetCurrency(dbRole, currencyType);
    }

    /*
     功能：（Game.PlayerActor / Game.AccountActor 邮箱内）增减指定货币类型的余额（下限归零）并返回最新余额。
     */
    public long AddCurrency(DbRole dbRole, CurrencyType currencyType, long deltaAmount)
    {
        return _playerManager.AddCurrency(dbRole, currencyType, deltaAmount);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验并扣除指定数量的货币，余额不足时返回 false。
     */
    public bool TrySpendCurrency(DbRole dbRole, CurrencyType currencyType, long costAmount)
    {
        return _playerManager.TrySpendCurrency(dbRole, currencyType, costAmount);
    }

    /*
     功能：（Game.PlayerActor / Game.AccountActor 邮箱内）构建 RoleBrief 角色摘要 Protobuf 协议。
     */
    public RoleBrief BuildRoleBrief(DbRole dbRole)
    {
        return _playerProtoManager.BuildRoleBrief(dbRole);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）构建 RoleDetail 全量角色主档 Protobuf 协议。
     */
    public RoleDetail BuildRoleDetail(DbRole dbRole, long teamId, int lineId, Dictionary<int, long>? attrsSnapshot, string todayKey)
    {
        return _playerProtoManager.BuildRoleDetail(dbRole, teamId, lineId, attrsSnapshot, todayKey);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）构建 ItemData 道具 Protobuf 协议。
     */
    public ItemData BuildItemProto(ItemDoc itemDoc)
    {
        return _playerProtoManager.BuildItemProto(itemDoc);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）构建 EquipSlotData 装备槽位 Protobuf 协议。
     */
    public EquipSlotData BuildEquipSlotProto(EquipSlotDoc equipSlotDoc)
    {
        return _playerProtoManager.BuildEquipSlotProto(equipSlotDoc);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）构建 SkillSlotEntry 技能槽 Protobuf 协议。
     */
    public SkillSlotEntry BuildSkillSlotProto(SkillSlotDoc skillSlotDoc)
    {
        return _playerProtoManager.BuildSkillSlotProto(skillSlotDoc);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）构建 PetData 宠物 Protobuf 协议。
     */
    public PetData BuildPetProto(PetDoc petDoc)
    {
        return _playerProtoManager.BuildPetProto(petDoc);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）构建 QuestEntry 任务 Protobuf 协议。
     */
    public QuestEntry BuildQuestProto(QuestDoc questDoc)
    {
        return _playerProtoManager.BuildQuestProto(questDoc);
    }

    /*
     功能：（Game.PlayerActor -> Redis）将角色战力、等级、爬塔、竞技场与全服战力指标同步至排行榜 Redis。
     */
    public Task SyncRoleRanksAsync(DbRole role)
    {
        return _playerManager.SyncRoleRanksAsync(role);
    }

    /*
     功能：（Game.MapService -> Game.PlayerService）无锁读取同节点在线角色的观摩快照副本（零数据库访问、零跨 Actor 互调死锁）。
     */
    public MapInspectPlayerResp? TryGetOnlineInspectSnapshot(long targetRoleId)
    {
        return _playerManager.TryGetOnlineInspectSnapshot(targetRoleId);
    }
}
