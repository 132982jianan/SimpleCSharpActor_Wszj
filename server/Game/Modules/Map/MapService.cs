using Common.Actor;
using Common.Context;
using Common.Di;
using Common.Modules.Config;
using Common.Rpc;
using Common.Service;
using Game.Modules.Map.Actor;
using Game.Modules.Map.Manager;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Game.Modules.Map;

/*
 功能：Map 领域对外唯一服务入口，负责封装对 Game.MapActor 的全部异步调用/投递，并编排 Player 阶段的地图进出、移动战斗、切图、切线与观摩请求。
 */
public sealed class MapService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private MapManager _mapManager = null!;
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private Cluster _cluster = null!;

    /*
     功能：（GameStart / DaemonRpcImpl -> Game.MapService）获取本节点当前活跃的 3D 地图实例总数（含常驻分线与动态副本）。
     */
    public int ActiveMapCount
    {
        get
        {
            return _mapManager.ActiveMapCount;
        }
    }

    /*
     功能：（GameStart -> Game.MapService -> Game.MapManager）启动本节点负责的全部常驻公共 3D 地图并开启 50ms 战斗驱动循环。
     */
    public Task OnAfterInitAsync()
    {
        return _mapManager.StartPublicMapsAndTickerAsync();
    }

    /*
     功能：（GameStart -> Game.MapService -> Game.MapManager）优雅停服时停止 50ms 地图调度驱动循环。
     */
    public Task OnShutdownAsync()
    {
        _mapManager.StopTicker();
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor / GameRpcImpl -> Game.MapService -> Game.MapManager）为指定公共地图路由本地最优分线（满员时自动扩容新分线）。
     */
    public Task<(bool Ok, long MapInstanceId, int LineId, float SpawnX, float SpawnZ)> RouteLocalPublicLineAsync(int mapId, int preferredLineId = 0)
    {
        return _mapManager.RouteLocalPublicLineAsync(mapId, preferredLineId);
    }

    /*
     功能：（Game.PlayerActor / GameRpcImpl -> Game.MapService -> Game.MapManager）动态创建单人副本、组队副本、爬塔或竞技场专属 MapActor 实例。
     */
    public Task<(bool Ok, long MapInstanceId, int LineId, float SpawnX, float SpawnZ)> CreateDynamicMapAsync(
        int mapId,
        int dungeonId,
        int dungeonType,
        int towerFloor,
        long creatorRoleId)
    {
        return _mapManager.CreateDynamicMapAsync(mapId, dungeonId, dungeonType, towerFloor, creatorRoleId);
    }

    /*
     功能：（Game.PlayerActor / GameRpcImpl -> Game.MapService -> Game.MapManager）查询指定地图在本节点上的全部公共分线负载快照。
     */
    public List<GameMapLineItem> QueryLocalLines(int mapId)
    {
        return _mapManager.QueryLocalLines(mapId);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）请求玩家实体进入指定 3D 地图实例并获取首帧九宫格 AOI 视野快照。
     */
    public Task<MapPlayerJoinAnswer?> JoinMapAsync(long mapInstanceId, MapPlayerJoinAsk joinAsk)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapPlayerJoinAsk, MapPlayerJoinAnswer>(
            new MapActorId(mapInstanceId),
            joinAsk);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）请求玩家实体离开当前 3D 地图实例并导出最新坐标、血蓝与持久化 Buff 快照。
     */
    public Task<MapPlayerLeaveAnswer?> LeaveMapAsync(long mapInstanceId, long roleId)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapPlayerLeaveAsk, MapPlayerLeaveAnswer>(
            new MapActorId(mapInstanceId),
            new MapPlayerLeaveAsk { RoleId = roleId });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）转发玩家 3D 移动同步请求至所在 MapActor 执行防作弊速度校验与 AOI 广播。
     */
    public Task<MapMoveAnswer?> CallMoveAsync(long mapInstanceId, long roleId, MapMoveReq moveReq)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapMoveAsk, MapMoveAnswer>(
            new MapActorId(mapInstanceId),
            new MapMoveAsk { RoleId = roleId, Req = moveReq });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）转发玩家施放技能或连招请求至所在 MapActor 驱动施法状态机。
     */
    public Task<MapUseSkillAnswer?> CallUseSkillAsync(long mapInstanceId, long roleId, MapUseSkillReq skillReq)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapUseSkillAsk, MapUseSkillAnswer>(
            new MapActorId(mapInstanceId),
            new MapUseSkillAsk { RoleId = roleId, Req = skillReq });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）转发玩家翻滚闪避请求至所在 MapActor 触发无敌帧与位移。
     */
    public Task<MapDodgeRollAnswer?> CallDodgeRollAsync(long mapInstanceId, long roleId, MapDodgeRollReq dodgeReq)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapDodgeRollAsk, MapDodgeRollAnswer>(
            new MapActorId(mapInstanceId),
            new MapDodgeRollAsk { RoleId = roleId, Req = dodgeReq });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）转发玩家主动打断当前施法前摇或引导的请求至所在 MapActor。
     */
    public Task<MapInterruptSkillAnswer?> CallInterruptSkillAsync(long mapInstanceId, long roleId)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapInterruptSkillAsk, MapInterruptSkillAnswer>(
            new MapActorId(mapInstanceId),
            new MapInterruptSkillAsk { RoleId = roleId });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）转发玩家拾取地面掉落物品请求至所在 MapActor 校验距离与归属。
     */
    public Task<MapPickDropAnswer?> CallPickDropAsync(long mapInstanceId, long roleId, MapPickItemReq pickReq)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapPickDropAsk, MapPickDropAnswer>(
            new MapActorId(mapInstanceId),
            new MapPickDropAsk { RoleId = roleId, Req = pickReq });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）转发玩家死亡复活请求至所在 MapActor 执行原地或复活点满血重生。
     */
    public Task<MapRespawnAnswer?> CallRespawnAsync(long mapInstanceId, long roleId, MapRespawnReq respawnReq)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapRespawnAsk, MapRespawnAnswer>(
            new MapActorId(mapInstanceId),
            new MapRespawnAsk { RoleId = roleId, Req = respawnReq });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）同步玩家切换后的 PK 模式至所在 MapActor 生效敌我阵营判定。
     */
    public Task<MapSetPkModeAnswer?> CallSetPkModeAsync(long mapInstanceId, long roleId, MapSetPkModeReq pkReq)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapSetPkModeAsk, MapSetPkModeAnswer>(
            new MapActorId(mapInstanceId),
            new MapSetPkModeAsk { RoleId = roleId, Req = pkReq });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）异步投递玩家从背包丢弃物品到当前场景地面的请求。
     */
    public void PostDropItem(long mapInstanceId, long roleId, int itemId, int count)
    {
        _actorManager.PostProto<MapActorId, MapActorState, MapDropItemAsk>(
            new MapActorId(mapInstanceId),
            new MapDropItemAsk { RoleId = roleId, ItemId = itemId, Count = count });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）将养成重算后的最新基础战斗属性快照异步同步给场景内战斗实体。
     */
    public void PostSyncAttrs(long mapInstanceId, long roleId, Dictionary<int, long> baseAttrs)
    {
        // 1. 组装属性同步请求消息
        var syncAsk = new MapSyncAttrsAsk { RoleId = roleId };
        foreach (var pair in baseAttrs)
        {
            syncAsk.Attrs.Add(new IntPair { Key = pair.Key, Value = pair.Value });
        }

        // 2. 投递至所在 MapActor 刷新运行时数值组件
        _actorManager.PostProto<MapActorId, MapActorState, MapSyncAttrsAsk>(new MapActorId(mapInstanceId), syncAsk);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）投递附近频道聊天消息至所在 MapActor 按九宫格 AOI 广播给周边玩家。
     */
    public void PostNearbyChat(long mapInstanceId, long roleId, ChatMessageEntry chatEntry)
    {
        _actorManager.PostProto<MapActorId, MapActorState, MapNearbyChatAsk>(
            new MapActorId(mapInstanceId),
            new MapNearbyChatAsk { RoleId = roleId, Message = chatEntry });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）响应 GM 刷怪指令，在玩家附近坐标即时刷新指定怪物。
     */
    public Task<MapGmSpawnMonsterAnswer?> CallGmSpawnMonsterAsync(long mapInstanceId, long roleId, int monsterId)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapGmSpawnMonsterAsk, MapGmSpawnMonsterAnswer>(
            new MapActorId(mapInstanceId),
            new MapGmSpawnMonsterAsk { RoleId = roleId, MonsterId = monsterId });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）响应 GM 或消耗品加 Buff 请求，同步施加指定 Buff 到玩家实体。
     */
    public Task<MapGmAddBuffAnswer?> CallGmAddBuffAsync(long mapInstanceId, long roleId, int buffId)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapGmAddBuffAsk, MapGmAddBuffAnswer>(
            new MapActorId(mapInstanceId),
            new MapGmAddBuffAsk { RoleId = roleId, BuffId = buffId });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）异步投递施加 Buff 请求到所在 MapActor。
     */
    public void PostGmAddBuff(long mapInstanceId, long roleId, int buffId)
    {
        _actorManager.PostProto<MapActorId, MapActorState, MapGmAddBuffAsk>(
            new MapActorId(mapInstanceId),
            new MapGmAddBuffAsk { RoleId = roleId, BuffId = buffId });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）同步切换玩家在场景中的坐骑上下马外观与移速加成状态。
     */
    public Task<MapMountToggleAnswer?> CallMountToggleAsync(long mapInstanceId, long roleId, bool mounted, int mountId)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapMountToggleAsk, MapMountToggleAnswer>(
            new MapActorId(mapInstanceId),
            new MapMountToggleAsk { RoleId = roleId, Mounted = mounted, MountId = mountId });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）异步投递坐骑骑乘状态变更到所在 MapActor。
     */
    public void PostMountToggle(long mapInstanceId, long roleId, bool mounted, int mountId)
    {
        _actorManager.PostProto<MapActorId, MapActorState, MapMountToggleAsk>(
            new MapActorId(mapInstanceId),
            new MapMountToggleAsk { RoleId = roleId, Mounted = mounted, MountId = mountId });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）查询玩家当前在场景中的实时战斗属性与生效 Buff 状态（GM 调试用）。
     */
    public Task<MapInspectStatsAnswer?> CallInspectStatsAsync(long mapInstanceId, long roleId)
    {
        return _actorManager.CallProtoAsync<MapActorId, MapActorState, MapInspectStatsAsk, MapInspectStatsAnswer>(
            new MapActorId(mapInstanceId),
            new MapInspectStatsAsk { RoleId = roleId });
    }

    /*
     功能：（Game.MapManager -> Game.MapActor）邮箱内处理地图实例初始化激活消息。
     */
    public Task<MapInitAnswer> HandleInitAsync(MapActor mapActor, MapInitAsk ask)
    {
        return _mapManager.HandleInitAsync(mapActor, ask);
    }

    /*
     功能：（Game.MapManager -> Game.MapActor）邮箱内处理 50ms 战斗、Buff、AI 与掉落定时驱动帧。
     */
    public Task<MapTickAnswer> HandleTickAsync(MapActor mapActor, MapTickAsk ask)
    {
        return _mapManager.HandleTickAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理玩家进图注册与首帧 AOI 快照构建。
     */
    public Task<MapPlayerJoinAnswer> HandlePlayerJoinAsync(MapActor mapActor, MapPlayerJoinAsk ask)
    {
        return _mapManager.HandlePlayerJoinAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理玩家离图快照导出及空动态副本回收。
     */
    public Task<MapPlayerLeaveAnswer> HandlePlayerLeaveAsync(MapActor mapActor, MapPlayerLeaveAsk ask)
    {
        return _mapManager.HandlePlayerLeaveAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理玩家移动校验与九宫格跨格广播。
     */
    public Task<MapMoveAnswer> HandleMoveAsync(MapActor mapActor, MapMoveAsk ask)
    {
        return _mapManager.HandleMoveAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理技能施放请求。
     */
    public Task<MapUseSkillAnswer> HandleUseSkillAsync(MapActor mapActor, MapUseSkillAsk ask)
    {
        return _mapManager.HandleUseSkillAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理动作翻滚闪避请求。
     */
    public Task<MapDodgeRollAnswer> HandleDodgeRollAsync(MapActor mapActor, MapDodgeRollAsk ask)
    {
        return _mapManager.HandleDodgeRollAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理主动取消施法请求。
     */
    public Task<MapInterruptSkillAnswer> HandleInterruptSkillAsync(MapActor mapActor, MapInterruptSkillAsk ask)
    {
        return _mapManager.HandleInterruptSkillAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理拾取地面掉落物品请求。
     */
    public Task<MapPickDropAnswer> HandlePickDropAsync(MapActor mapActor, MapPickDropAsk ask)
    {
        return _mapManager.HandlePickDropAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理玩家死亡复活请求。
     */
    public Task<MapRespawnAnswer> HandleRespawnAsync(MapActor mapActor, MapRespawnAsk ask)
    {
        return _mapManager.HandleRespawnAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理玩家切换 PK 模式请求。
     */
    public Task<MapSetPkModeAnswer> HandleSetPkModeAsync(MapActor mapActor, MapSetPkModeAsk ask)
    {
        return _mapManager.HandleSetPkModeAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理玩家向地面丢弃物品请求。
     */
    public Task<MapDropItemAnswer> HandleDropItemAsync(MapActor mapActor, MapDropItemAsk ask)
    {
        return _mapManager.HandleDropItemAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理玩家基础战斗属性同步请求。
     */
    public Task<MapSyncAttrsAnswer> HandleSyncAttrsAsync(MapActor mapActor, MapSyncAttrsAsk ask)
    {
        return _mapManager.HandleSyncAttrsAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理附近频道聊天 AOI 广播请求。
     */
    public Task<MapNearbyChatAnswer> HandleNearbyChatAsync(MapActor mapActor, MapNearbyChatAsk ask)
    {
        return _mapManager.HandleNearbyChatAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理 GM 刷怪请求。
     */
    public Task<MapGmSpawnMonsterAnswer> HandleGmSpawnMonsterAsync(MapActor mapActor, MapGmSpawnMonsterAsk ask)
    {
        return _mapManager.HandleGmSpawnMonsterAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理施加指定 Buff 请求。
     */
    public Task<MapGmAddBuffAnswer> HandleGmAddBuffAsync(MapActor mapActor, MapGmAddBuffAsk ask)
    {
        return _mapManager.HandleGmAddBuffAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理上下坐骑外观与移速同步请求。
     */
    public Task<MapMountToggleAnswer> HandleMountToggleAsync(MapActor mapActor, MapMountToggleAsk ask)
    {
        return _mapManager.HandleMountToggleAsync(mapActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内处理查询玩家实时战斗属性快照请求。
     */
    public Task<MapInspectStatsAnswer> HandleInspectStatsAsync(MapActor mapActor, MapInspectStatsAsk ask)
    {
        return _mapManager.HandleInspectStatsAsync(mapActor, ask);
    }

    // ==================== 玩家地图与战斗客户端请求编排 ====================

    /*
     功能：（Game.PlayerActor -> Game.MapActor -> Game.SessionActor / Center）编排玩家进图流程：按需路由本地公共分线、调用 MapActor 进图并下发首帧 AOI 快照与 Center 状态同步。
     */
    public async Task HandleMapEnterReqAsync(PlayerActor playerActor, MapEnterReq enterReq)
    {
        var state = playerActor.MustState();
        var role = state.DbRole;
        var mapInstanceId = state.CurrentMapInstanceId;
        var lineId = state.CurrentLineId;

        // 1. 若尚未绑定目标地图实例，则按角色当前 MapId 路由本地公共分线（失败时兜底回新手村 101）
        if (mapInstanceId <= 0L)
        {
            var route = await RouteLocalPublicLineAsync(role.MapId);
            if (!route.Ok)
            {
                route = await RouteLocalPublicLineAsync(101);
                if (route.Ok)
                {
                    role.MapId = 101;
                    role.PosX = route.SpawnX;
                    role.PosZ = route.SpawnZ;
                }
            }
            if (!route.Ok)
            {
                _playerService.PushToPlayer(state, new MapEnterResp { Code = ErrorCode.MapNotInScene });
                return;
            }
            mapInstanceId = route.MapInstanceId;
            lineId = route.LineId;
            state.CurrentMapInstanceId = mapInstanceId;
            state.CurrentLineId = lineId;
        }

        // 2. 构造完整实体进图参数并调用目标 MapActor 加入场景
        var joinAsk = _playerService.BuildMapPlayerJoinAsk(state);
        var joinAnswer = await JoinMapAsync(mapInstanceId, joinAsk);
        if (joinAnswer is not { Ok: true })
        {
            _playerService.PushToPlayer(state, new MapEnterResp { Code = ErrorCode.MapNotInScene });
            return;
        }

        // 3. 反序列化首帧 MapEnterResp 推送给客户端，并上报 Center 刷新玩家所在地图与分线
        var enterResp = MapEnterResp.Parser.ParseFrom(joinAnswer.EnterRespBytes);
        _playerService.PushToPlayer(state, enterResp);
        _playerService.NotifyCenterPlayerUpdate(state);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor -> Game.SessionActor）处理玩家 3D 移动请求并将场景校验结果回包给客户端。
     */
    public async Task HandleMapMoveReqAsync(PlayerActor playerActor, MapMoveReq moveReq)
    {
        var state = playerActor.MustState();
        if (state.CurrentMapInstanceId <= 0L)
        {
            return;
        }
        var answer = await CallMoveAsync(state.CurrentMapInstanceId, state.DbRole.RoleId, moveReq);
        if (answer is { Ok: true, Resp: not null })
        {
            _playerService.PushToPlayer(state, answer.Resp);
        }
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor -> Game.SessionActor）处理玩家施放技能请求并将施法结果回包给客户端。
     */
    public async Task HandleMapUseSkillReqAsync(PlayerActor playerActor, MapUseSkillReq useSkillReq)
    {
        var state = playerActor.MustState();
        if (state.CurrentMapInstanceId <= 0L)
        {
            return;
        }
        var answer = await CallUseSkillAsync(state.CurrentMapInstanceId, state.DbRole.RoleId, useSkillReq);
        if (answer is { Ok: true, Resp: not null })
        {
            _playerService.PushToPlayer(state, answer.Resp);
        }
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor -> Game.SessionActor）处理玩家翻滚闪避请求并将冷却与位移结果回包给客户端。
     */
    public async Task HandleMapDodgeRollReqAsync(PlayerActor playerActor, MapDodgeRollReq dodgeReq)
    {
        var state = playerActor.MustState();
        if (state.CurrentMapInstanceId <= 0L)
        {
            return;
        }
        var answer = await CallDodgeRollAsync(state.CurrentMapInstanceId, state.DbRole.RoleId, dodgeReq);
        if (answer is { Ok: true, Resp: not null })
        {
            _playerService.PushToPlayer(state, answer.Resp);
        }
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor -> Game.SessionActor）处理玩家打断施法请求并将结果回包给客户端。
     */
    public async Task HandleMapInterruptSkillReqAsync(PlayerActor playerActor, MapInterruptSkillReq interruptReq)
    {
        var state = playerActor.MustState();
        if (state.CurrentMapInstanceId <= 0L)
        {
            return;
        }
        var answer = await CallInterruptSkillAsync(state.CurrentMapInstanceId, state.DbRole.RoleId);
        if (answer is { Ok: true, Resp: not null })
        {
            _playerService.PushToPlayer(state, answer.Resp);
        }
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor -> Game.SessionActor）处理玩家拾取地面掉落物品请求并将拾取结果回包给客户端。
     */
    public async Task HandleMapPickItemReqAsync(PlayerActor playerActor, MapPickItemReq pickReq)
    {
        var state = playerActor.MustState();
        if (state.CurrentMapInstanceId <= 0L)
        {
            return;
        }
        var answer = await CallPickDropAsync(state.CurrentMapInstanceId, state.DbRole.RoleId, pickReq);
        if (answer is { Ok: true, Resp: not null })
        {
            _playerService.PushToPlayer(state, answer.Resp);
        }
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor -> Game.SessionActor）处理玩家死亡复活请求，原地复活时先校验并扣除钻石再通知 MapActor 执行重生。
     */
    public async Task HandleMapRespawnReqAsync(PlayerActor playerActor, MapRespawnReq respawnReq)
    {
        // 1. 原地复活（RespawnType == 2）先扣除 50 钻石，余额不足直接拒绝
        var state = playerActor.MustState();
        if (respawnReq.RespawnType == 2 && !_playerService.TrySpendCurrency(state.DbRole, CurrencyType.CurrencyDiamond, 50))
        {
            _playerService.PushToPlayer(state, new MapRespawnResp { Code = ErrorCode.CurrencyNotEnough });
            return;
        }

        // 2. 转发至所在 MapActor 执行场景内满血复活并回包
        if (state.CurrentMapInstanceId <= 0L)
        {
            return;
        }
        var answer = await CallRespawnAsync(state.CurrentMapInstanceId, state.DbRole.RoleId, respawnReq);
        if (answer is { Ok: true, Resp: not null })
        {
            _playerService.PushToPlayer(state, answer.Resp);
        }
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor -> Game.SessionActor）处理玩家切换 PK 模式请求，更新主档后同步至所在 MapActor 生效。
     */
    public async Task HandleMapSetPkModeReqAsync(PlayerActor playerActor, MapSetPkModeReq pkReq)
    {
        // 1. 钳制合法 PK 模式范围并写入角色主档标脏
        var state = playerActor.MustState();
        state.DbRole.PkMode = Math.Clamp(pkReq.PkMode, 0, 2);
        state.Dirty = true;

        // 2. 同步至所在 MapActor 并回包给客户端
        if (state.CurrentMapInstanceId <= 0L)
        {
            return;
        }
        var answer = await CallSetPkModeAsync(state.CurrentMapInstanceId, state.DbRole.RoleId, pkReq);
        if (answer is { Ok: true, Resp: not null })
        {
            _playerService.PushToPlayer(state, answer.Resp);
        }
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor / Center / Game.SessionActor）处理玩家传送阵或世界地图切图请求：同进程类型直接无缝切图，跨节点则经 Center 路由或切回本服触发直连切服。
     */
    public async Task HandleMapChangeMapReqAsync(PlayerActor playerActor, MapChangeMapReq changeReq)
    {
        // 1. 校验目标地图配置存在、非副本且满足角色最低准入等级
        var state = playerActor.MustState();
        var role = state.DbRole;
        var targetMapConfig = _mmoConfigModule.Tables.TbMapConfig.GetOrDefault(changeReq.TargetMapId);
        if (targetMapConfig is null || targetMapConfig.IsDungeon)
        {
            _playerService.PushToPlayer(state, new MapChangeMapResp { Code = ErrorCode.MapPortalInvalid });
            return;
        }
        if (role.Level < targetMapConfig.MinLevel)
        {
            _playerService.PushToPlayer(state, new MapChangeMapResp { Code = ErrorCode.MapLevelTooLow });
            return;
        }

        // 2. 若目标地图在当前进程类型下（本服->本服，或跨服->跨服公共图）：直接同进程切图不断 WS
        if (targetMapConfig.IsCross == NodeContext.IsCrossGame)
        {
            var route = await RouteLocalPublicLineAsync(targetMapConfig.MapId);
            if (!route.Ok)
            {
                _playerService.PushToPlayer(state, new MapChangeMapResp { Code = ErrorCode.MapLineNotFound });
                return;
            }
            if (state.CurrentMapInstanceId > 0L)
            {
                await LeaveMapAsync(state.CurrentMapInstanceId, role.RoleId);
            }
            role.MapId = targetMapConfig.MapId;
            role.PosX = route.SpawnX;
            role.PosY = 0f;
            role.PosZ = route.SpawnZ;
            if (!targetMapConfig.IsCross)
            {
                role.HomeMapId = targetMapConfig.MapId;
                role.HomePosX = route.SpawnX;
                role.HomePosZ = route.SpawnZ;
            }
            state.CurrentMapInstanceId = route.MapInstanceId;
            state.CurrentLineId = route.LineId;
            state.Dirty = true;

            _playerService.PushToPlayer(state, new MapChangeMapResp { Code = ErrorCode.ErrOk, CrossTransfer = false, TargetMapId = targetMapConfig.MapId });
            _playerService.PushToPlayer(state, new MapSwitchPush
            {
                MapId = targetMapConfig.MapId,
                MapInstanceId = route.MapInstanceId,
                LineId = route.LineId,
                Pos = new Vector3Proto { X = route.SpawnX, Y = 0f, Z = route.SpawnZ }
            });
            return;
        }

        // 3. 目标地图需要跨节点直连切服（本服 -> cross 经 Center 路由，或 cross -> 归属 normal 本服）
        if (targetMapConfig.IsCross)
        {
            var crossRoute = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
                centerRpcClient.RouteCrossPublicMapAsync(new CenterRouteCrossMapAsk { MapId = targetMapConfig.MapId }, callOptions));
            if (crossRoute is not { Ok: true })
            {
                _playerService.PushToPlayer(state, new MapChangeMapResp { Code = ErrorCode.ErrServerBusy });
                return;
            }
            _playerService.PushToPlayer(state, new MapChangeMapResp { Code = ErrorCode.ErrOk, CrossTransfer = true, TargetMapId = targetMapConfig.MapId });
            await _playerService.ExecuteCrossTransferOutAsync(
                playerActor,
                crossRoute.TargetCrossNodeId,
                targetMapConfig.MapId,
                crossRoute.MapInstanceId,
                crossRoute.LineId,
                crossRoute.SpawnX,
                crossRoute.SpawnY,
                crossRoute.SpawnZ,
                crossRoute.ReservationToken,
                isCross: true);
        }
        else
        {
            // 跨服切回归属 normal 本服
            _playerService.PushToPlayer(state, new MapChangeMapResp { Code = ErrorCode.ErrOk, CrossTransfer = true, TargetMapId = targetMapConfig.MapId });
            await _playerService.ExecuteCrossTransferOutAsync(
                playerActor,
                role.SectorId,
                targetMapConfig.MapId,
                0L,
                1,
                targetMapConfig.SpawnX,
                0f,
                targetMapConfig.SpawnZ,
                string.Empty,
                isCross: false);
        }
    }

    /*
     功能：（Game.PlayerActor -> Center / Game.MapManager -> Game.SessionActor）查询当前所在地图的分线列表（跨服图向 Center 汇总，本服图直接读本地分线表）。
     */
    public async Task HandleMapLineListReqAsync(PlayerActor playerActor, MapLineListReq lineListReq)
    {
        // 1. 初始化当前地图与分线响应对象
        var state = playerActor.MustState();
        var mapId = state.DbRole.MapId;
        var response = new MapLineListResp
        {
            Code = ErrorCode.ErrOk,
            MapId = mapId,
            CurrentLineId = state.CurrentLineId
        };

        // 2. 跨服节点向 Center 拉取跨服聚合分线列表，本服节点直接查询本地分线快照
        if (NodeContext.IsCrossGame)
        {
            var crossLines = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
                centerRpcClient.QueryCrossMapLinesAsync(new CenterQueryCrossLinesAsk { MapId = mapId }, callOptions));
            if (crossLines is { Ok: true } && !crossLines.LinesPayload.IsEmpty)
            {
                var merged = MapLineListResp.Parser.ParseFrom(crossLines.LinesPayload);
                response.Lines.AddRange(merged.Lines);
            }
        }
        else
        {
            foreach (var lineItem in QueryLocalLines(mapId))
            {
                response.Lines.Add(new MapLineInfo
                {
                    LineId = lineItem.LineId,
                    PlayerCount = lineItem.PlayerCount,
                    MaxPlayers = lineItem.MaxPlayers,
                    NodeId = lineItem.NodeId
                });
            }
        }

        // 3. 向客户端下发分线列表应答
        _playerService.PushToPlayer(state, response);
    }

    /*
     功能：（Game.PlayerActor -> Game.MapManager / Game.MapActor -> Game.SessionActor）处理玩家同图切线请求，路由目标分线、离开旧分线并推送切图通知。
     */
    public async Task HandleMapSwitchLineReqAsync(PlayerActor playerActor, MapSwitchLineReq switchLineReq)
    {
        // 1. 按期望分线号路由本地目标公共分线
        var state = playerActor.MustState();
        var route = await RouteLocalPublicLineAsync(state.DbRole.MapId, switchLineReq.TargetLineId);
        if (!route.Ok)
        {
            _playerService.PushToPlayer(state, new MapSwitchLineResp { Code = ErrorCode.MapLineNotFound });
            return;
        }

        // 2. 离开当前分线 MapActor 并更新角色当前绑定的地图实例与分线编号
        if (state.CurrentMapInstanceId > 0L)
        {
            await LeaveMapAsync(state.CurrentMapInstanceId, state.DbRole.RoleId);
        }
        state.CurrentMapInstanceId = route.MapInstanceId;
        state.CurrentLineId = route.LineId;

        // 3. 下发切线成功应答与 MapSwitchPush 引导客户端重新进图
        _playerService.PushToPlayer(state, new MapSwitchLineResp { Code = ErrorCode.ErrOk, TargetLineId = route.LineId });
        _playerService.PushToPlayer(state, new MapSwitchPush
        {
            MapId = state.DbRole.MapId,
            MapInstanceId = route.MapInstanceId,
            LineId = route.LineId,
            Pos = new Vector3Proto { X = state.DbRole.PosX, Y = state.DbRole.PosY, Z = state.DbRole.PosZ }
        });
    }

    /*
     功能：（Game.PlayerActor -> 目标 PlayerActor / 兜底 MongoDB）优先从同节点在线 PlayerActor 内存态读取角色观摩详情，离线或跨服时再兜底查询 MongoDB。
     */
    public async Task HandleMapInspectPlayerReqAsync(PlayerActor playerActor, MapInspectPlayerReq inspectReq)
    {
        // 1. 观摩自身时直接读取当前 PlayerActor 内存态（严禁自调用死锁）
        var playerState = playerActor.MustState();
        if (inspectReq.TargetRoleId == playerState.DbRole.RoleId)
        {
            var selfResponse = new MapInspectPlayerResp
            {
                Code = ErrorCode.ErrOk,
                Brief = _playerService.BuildRoleBrief(playerState.DbRole),
                GuildName = playerState.DbRole.GuildName,
                TitleId = playerState.DbRole.TitleId
            };
            foreach (var equipSlot in playerState.DbRole.EquipSlots)
            {
                selfResponse.Equips.Add(_playerService.BuildEquipSlotProto(equipSlot));
            }
            _playerService.PushToPlayer(playerState, selfResponse);
            return;
        }

        // 2. 优先无锁读取同节点在线角色的内存观摩快照（零数据库访问、零跨 Actor 死锁）
        var onlineInspectResponse = _playerService.TryGetOnlineInspectSnapshot(inspectReq.TargetRoleId);
        if (onlineInspectResponse is not null)
        {
            _playerService.PushToPlayer(playerState, onlineInspectResponse);
            return;
        }

        // 3. 目标角色不在线或位于其他节点时兜底查询共享单 MongoDB
        var targetRole = await Common.Mongo.GameDb.Global.DbRole.FindByIdAsync(inspectReq.TargetRoleId);
        if (targetRole is null || targetRole.Deleted)
        {
            _playerService.PushToPlayer(playerState, new MapInspectPlayerResp { Code = ErrorCode.RoleNotFound });
            return;
        }

        var response = new MapInspectPlayerResp
        {
            Code = ErrorCode.ErrOk,
            Brief = _playerService.BuildRoleBrief(targetRole),
            GuildName = targetRole.GuildName,
            TitleId = targetRole.TitleId
        };
        foreach (var equipSlot in targetRole.EquipSlots)
        {
            response.Equips.Add(_playerService.BuildEquipSlotProto(equipSlot));
        }
        _playerService.PushToPlayer(playerState, response);
    }
}
