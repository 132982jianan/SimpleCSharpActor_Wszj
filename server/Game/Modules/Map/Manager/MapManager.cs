using System.Collections.Concurrent;
using Common.Actor;
using Common.Context;
using Common.Di;
using Common.Modules.Config;
using Common.Modules.Id;
using Common.Rpc;
using Common.Time;
using Game.Modules.Map.Actor;
using Game.Modules.Map.Engine;
using Game.Modules.Player;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Game.Modules.Map.Manager;

/*
 功能：本进程 3D 地图分线注册表、动态副本创建回收与 50ms (20Hz) 高精度驱动管理器，负责维护 MapActor 实例映射并承接 MapActor 邮箱内的全部场景指令。
 */
public sealed class MapManager
{
    private sealed class MapLineRecord
    {
        public int MapId { get; init; }
        public int LineId { get; init; }
        public long MapInstanceId { get; init; }
        public bool IsDynamic { get; init; }
        public int PlayerCount;
    }

    [Inject] private ActorManager _actorManager = null!;
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private GlobalConfigModule _globalConfigModule = null!;
    [Inject] private IdService _idService = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private Cluster _cluster = null!;

    private readonly ConcurrentDictionary<long, MapLineRecord> _instances = new();
    private readonly ConcurrentDictionary<int, List<MapLineRecord>> _publicLinesByMapId = new();
    private readonly object _lineLock = new();
    private CancellationTokenSource? _tickCancellationSource;

    /*
     功能：（GameStart / DaemonRpcImpl -> Game.MapManager）返回当前节点上存活的 3D 地图实例总数。
     */
    public int ActiveMapCount
    {
        get
        {
            return _instances.Count;
        }
    }

    /*
     功能：（Game.MapManager -> Game.MapActor）按当前节点类型（normal / cross）预创建全部常驻公共地图 1 线，并启动 50ms 高精度战斗驱动循环（空闲常驻图自动降频为 1Hz）。
     */
    public async Task StartPublicMapsAndTickerAsync()
    {
        // 1. 遍历地图配置表，为属于当前节点类型的全部非副本地图预创建 1 号常驻公共分线
        var isCrossNode = NodeContext.IsCrossGame;
        foreach (var mapConfig in _mmoConfigModule.Tables.TbMapConfig.DataList)
        {
            if (mapConfig.IsDungeon)
            {
                continue;
            }
            if (mapConfig.IsCross != isCrossNode)
            {
                continue;
            }
            await CreatePublicLineAsync(mapConfig.MapId, lineId: 1);
        }

        // 2. 启动 50ms (20Hz) 高精度单线程战斗与 AI 驱动循环（无玩家的常驻公共地图自动降频为 1Hz，降低空闲开销）
        _tickCancellationSource = new CancellationTokenSource();
        var cancellationToken = _tickCancellationSource.Token;
        _ = Task.Run(async () =>
        {
            using var periodicTimer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
            var tickCounter = 0L;
            while (!cancellationToken.IsCancellationRequested && await periodicTimer.WaitForNextTickAsync(cancellationToken))
            {
                tickCounter++;
                var nowMillis = GameClock.Global.NowMillis;
                var tickAsk = new MapTickAsk { NowMillis = nowMillis };
                var isIdleSlowTick = tickCounter % 20 == 0;
                foreach (var mapEntry in _instances)
                {
                    var mapRecord = mapEntry.Value;
                    if (mapRecord.PlayerCount <= 0 && !mapRecord.IsDynamic && !isIdleSlowTick)
                    {
                        continue;
                    }
                    _actorManager.PostProto<MapActorId, MapActorState, MapTickAsk>(new MapActorId(mapEntry.Key), tickAsk);
                }
            }
        }, cancellationToken);

        // 3. 输出常驻地图拉起完成与调度循环启动日志
        Serilog.Log.Information("MapManager 已拉起 {Count} 张常驻 3D 地图并启动 50ms 战斗调度循环 (isCross={IsCross})",
            _instances.Count, isCrossNode);
    }

    /*
     功能：（GameStart -> Game.MapManager）取消 50ms 地图战斗调度驱动循环。
     */
    public void StopTicker()
    {
        _tickCancellationSource?.Cancel();
    }

    /*
     功能：（Game.PlayerActor / GameRpcImpl -> Game.MapManager -> Game.MapActor）为公共地图选择未超软上限的本地分线（优先满足指定分线号），全满时自动扩容创建新分线。
     */
    public async Task<(bool Ok, long MapInstanceId, int LineId, float SpawnX, float SpawnZ)> RouteLocalPublicLineAsync(int mapId, int preferredLineId)
    {
        // 1. 校验地图配置为本节点类型承载的合法公共地图
        var mapConfig = _mmoConfigModule.Tables.TbMapConfig.GetOrDefault(mapId);
        if (mapConfig is null || mapConfig.IsDungeon || mapConfig.IsCross != NodeContext.IsCrossGame)
        {
            return (false, 0L, 0, 0f, 0f);
        }

        // 2. 在分线锁内查找期望分线或首个未达人数软上限的已有分线，并计算新分线候选编号
        var softLimit = Math.Max(10, _globalConfigModule.Current.MapLineSoftLimit);
        MapLineRecord? chosenLine = null;
        var nextLineId = 1;

        lock (_lineLock)
        {
            if (_publicLinesByMapId.TryGetValue(mapId, out var lines) && lines.Count > 0)
            {
                if (preferredLineId > 0)
                {
                    chosenLine = lines.FirstOrDefault(line => line.LineId == preferredLineId && line.PlayerCount < softLimit);
                }
                chosenLine ??= lines.FirstOrDefault(line => line.PlayerCount < softLimit);
                nextLineId = lines.Max(line => line.LineId) + 1;
            }
        }

        // 3. 若现有分线均满员则动态创建新分线，并返回选中的分线实例与出生点坐标
        if (chosenLine is null)
        {
            chosenLine = await CreatePublicLineAsync(mapId, nextLineId);
        }

        return chosenLine is not null
            ? (true, chosenLine.MapInstanceId, chosenLine.LineId, mapConfig.SpawnX, mapConfig.SpawnZ)
            : (false, 0L, 0, 0f, 0f);
    }

    /*
     功能：（Game.PlayerActor / GameRpcImpl -> Game.MapManager -> Game.MapActor）分配动态地图实例编号、构造副本世界引擎并拉起对应动态 MapActor。
     */
    public async Task<(bool Ok, long MapInstanceId, int LineId, float SpawnX, float SpawnZ)> CreateDynamicMapAsync(
        int mapId,
        int dungeonId,
        int dungeonType,
        int towerFloor,
        long creatorRoleId)
    {
        // 1. 校验副本基础地图配置有效
        var mapConfig = _mmoConfigModule.Tables.TbMapConfig.GetOrDefault(mapId);
        if (mapConfig is null)
        {
            return (false, 0L, 0, 0f, 0f);
        }

        // 2. 分配全局唯一 MapInstanceId、构建场景世界引擎并登记到动态实例表
        var mapInstanceId = await _idService.NextMapInstanceIdAsync();
        var engine = BuildWorldEngine(mapConfig, mapInstanceId, lineId: 1, dungeonId, dungeonType, towerFloor);
        var record = new MapLineRecord
        {
            MapId = mapId,
            LineId = 1,
            MapInstanceId = mapInstanceId,
            IsDynamic = true
        };
        _instances[mapInstanceId] = record;

        // 3. 以世界引擎为初始状态同步激活目标 MapActor 并返回实例与出生点信息
        await _actorManager.CallProtoWithInitialStateAsync<MapActorId, MapActorState, MapInitAsk, MapInitAnswer>(
            new MapActorId(mapInstanceId),
            new MapInitAsk
            {
                MapId = mapId,
                MapInstanceId = mapInstanceId,
                LineId = 1,
                DungeonId = dungeonId,
                DungeonType = dungeonType,
                TowerFloor = towerFloor,
                CreatorRoleId = creatorRoleId
            },
            new MapActorState(engine));

        return (true, mapInstanceId, 1, mapConfig.SpawnX, mapConfig.SpawnZ);
    }

    /*
     功能：（Game.PlayerActor / GameRpcImpl -> Game.MapManager）加锁拷贝指定公共地图在本节点上的全部分线负载快照。
     */
    public List<GameMapLineItem> QueryLocalLines(int mapId)
    {
        var result = new List<GameMapLineItem>();
        var softLimit = Math.Max(10, _globalConfigModule.Current.MapLineSoftLimit);
        lock (_lineLock)
        {
            if (_publicLinesByMapId.TryGetValue(mapId, out var lines))
            {
                foreach (var line in lines)
                {
                    result.Add(new GameMapLineItem
                    {
                        LineId = line.LineId,
                        MapInstanceId = line.MapInstanceId,
                        PlayerCount = line.PlayerCount,
                        MaxPlayers = softLimit,
                        NodeId = NodeContext.NodeId.Id
                    });
                }
            }
        }
        return result;
    }

    /*
     功能：（Game.MapManager -> Game.MapActor）邮箱内完成 MapActor 初始化激活应答。
     */
    public Task<MapInitAnswer> HandleInitAsync(MapActor mapActor, MapInitAsk initAsk)
    {
        return Task.FromResult(new MapInitAnswer { Ok = true });
    }

    /*
     功能：（Game.MapManager -> Game.MapActor）邮箱内推进一帧场景世界引擎模拟并同步最新在线人数到实例记录表。
     */
    public Task<MapTickAnswer> HandleTickAsync(MapActor mapActor, MapTickAsk tickAsk)
    {
        // 1. 校验状态并驱动场景引擎执行 50ms 逻辑帧（移动、技能、Buff、AI、副本结算）
        var state = mapActor.State;
        if (state is null)
        {
            return Task.FromResult(new MapTickAnswer { Ok = false });
        }
        state.Engine.Tick(tickAsk.NowMillis);

        // 2. 刷新地图实例记录表中的实时玩家计数供降频与分线路由参考
        if (_instances.TryGetValue(mapActor.Id.MapInstanceId, out var record))
        {
            record.PlayerCount = state.Engine.PlayerCount;
        }
        return Task.FromResult(new MapTickAnswer { Ok = true });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor）邮箱内将玩家加入场景世界引擎、刷新分线人数并返回首帧 MapEnterResp 字节快照。
     */
    public Task<MapPlayerJoinAnswer> HandlePlayerJoinAsync(MapActor mapActor, MapPlayerJoinAsk joinAsk)
    {
        // 1. 校验地图状态并在场景世界引擎中注册玩家实体、构建首帧 AOI 快照
        var state = mapActor.State;
        if (state is null)
        {
            return Task.FromResult(new MapPlayerJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.MapNotInScene });
        }
        var enterResp = state.Engine.HandlePlayerJoin(joinAsk);

        // 2. 更新分线实时人数并回传序列化后的首帧进图响应字节
        if (_instances.TryGetValue(mapActor.Id.MapInstanceId, out var record))
        {
            record.PlayerCount = state.Engine.PlayerCount;
        }
        return Task.FromResult(new MapPlayerJoinAnswer
        {
            Ok = true,
            EnterRespBytes = ByteString.CopyFrom(enterResp.ToByteArray())
        });
    }

    /*
     功能：（Game.PlayerActor -> Game.MapActor -> Center）邮箱内执行玩家离图并导出快照；若为动态副本且已清空玩家则销毁 MapActor，跨服节点同步上报 Center 回收。
     */
    public Task<MapPlayerLeaveAnswer> HandlePlayerLeaveAsync(MapActor mapActor, MapPlayerLeaveAsk leaveAsk)
    {
        // 1. 校验状态并从场景世界引擎移除玩家实体，导出最新血蓝、坐标与持久化 Buff
        var state = mapActor.State;
        if (state is null)
        {
            return Task.FromResult(new MapPlayerLeaveAnswer { Ok = false });
        }
        var leaveAnswer = state.Engine.HandlePlayerLeave(leaveAsk.RoleId);

        // 2. 刷新人数；若动态副本已无人，移除实例注册、关闭 MapActor 并在跨服节点通知 Center 回收
        if (_instances.TryGetValue(mapActor.Id.MapInstanceId, out var record))
        {
            record.PlayerCount = state.Engine.PlayerCount;
            if (record.IsDynamic && record.PlayerCount <= 0)
            {
                _instances.TryRemove(mapActor.Id.MapInstanceId, out _);
                mapActor.Close();
                if (NodeContext.IsCrossGame)
                {
                    _cluster.PostCenter((centerRpcClient, callOptions) =>
                        centerRpcClient.ReportDynamicMapClosedAsync(new CenterMapClosedAsk
                        {
                            MapInstanceId = mapActor.Id.MapInstanceId,
                            CrossNodeId = NodeContext.NodeId.Id
                        }, callOptions));
                }
            }
        }
        return Task.FromResult(leaveAnswer);
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎处理玩家 3D 移动同步与九宫格跨格广播。
     */
    public Task<MapMoveAnswer> HandleMoveAsync(MapActor mapActor, MapMoveAsk moveAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapMoveAnswer { Ok = false } : state.Engine.HandleMoveAsk(moveAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎处理技能释放与连招判定。
     */
    public Task<MapUseSkillAnswer> HandleUseSkillAsync(MapActor mapActor, MapUseSkillAsk skillAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapUseSkillAnswer { Ok = false } : state.Engine.HandleUseSkillAsk(skillAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎处理动作翻滚闪避与无敌帧。
     */
    public Task<MapDodgeRollAnswer> HandleDodgeRollAsync(MapActor mapActor, MapDodgeRollAsk dodgeAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapDodgeRollAnswer { Ok = false } : state.Engine.HandleDodgeRollAsk(dodgeAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎处理主动取消前摇或引导施法。
     */
    public Task<MapInterruptSkillAnswer> HandleInterruptSkillAsync(MapActor mapActor, MapInterruptSkillAsk interruptAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapInterruptSkillAnswer { Ok = false } : state.Engine.HandleInterruptSkillAsk(interruptAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎处理地面掉落物品拾取校验与回调。
     */
    public Task<MapPickDropAnswer> HandlePickDropAsync(MapActor mapActor, MapPickDropAsk pickAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapPickDropAnswer { Ok = false } : state.Engine.HandlePickDropAsk(pickAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎处理玩家死亡复活与视野重同步。
     */
    public Task<MapRespawnAnswer> HandleRespawnAsync(MapActor mapActor, MapRespawnAsk respawnAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapRespawnAnswer { Ok = false } : state.Engine.HandleRespawnAsk(respawnAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎更新玩家 PK 模式并广播变更。
     */
    public Task<MapSetPkModeAnswer> HandleSetPkModeAsync(MapActor mapActor, MapSetPkModeAsk pkAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapSetPkModeAnswer { Ok = false } : state.Engine.HandleSetPkModeAsk(pkAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎在玩家脚下生成丢弃物品掉落实体。
     */
    public Task<MapDropItemAnswer> HandleDropItemAsync(MapActor mapActor, MapDropItemAsk dropAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapDropItemAnswer { Ok = false } : state.Engine.HandleDropItemAsk(dropAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎同步最新养成基础属性到战斗实体数值组件。
     */
    public Task<MapSyncAttrsAnswer> HandleSyncAttrsAsync(MapActor mapActor, MapSyncAttrsAsk syncAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapSyncAttrsAnswer { Ok = false } : state.Engine.HandleSyncAttrsAsk(syncAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎向说话玩家九宫格内所有在线玩家广播附近聊天。
     */
    public Task<MapNearbyChatAnswer> HandleNearbyChatAsync(MapActor mapActor, MapNearbyChatAsk chatAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapNearbyChatAnswer { Ok = false } : state.Engine.HandleNearbyChatAsk(chatAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎响应 GM 刷怪调试指令。
     */
    public Task<MapGmSpawnMonsterAnswer> HandleGmSpawnMonsterAsync(MapActor mapActor, MapGmSpawnMonsterAsk spawnAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapGmSpawnMonsterAnswer { Ok = false } : state.Engine.HandleGmSpawnMonsterAsk(spawnAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎为玩家施加指定 Buff（GM 或消耗品）。
     */
    public Task<MapGmAddBuffAnswer> HandleGmAddBuffAsync(MapActor mapActor, MapGmAddBuffAsk buffAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapGmAddBuffAnswer { Ok = false } : state.Engine.HandleGmAddBuffAsk(buffAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎切换玩家坐骑外观与移速并向视野广播。
     */
    public Task<MapMountToggleAnswer> HandleMountToggleAsync(MapActor mapActor, MapMountToggleAsk mountAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapMountToggleAnswer { Ok = false } : state.Engine.HandleMountToggleAsk(mountAsk));
    }

    /*
     功能：（Game.MapActor 邮箱内）委托场景世界引擎导出玩家当前运行时战斗属性与 Buff 调试快照。
     */
    public Task<MapInspectStatsAnswer> HandleInspectStatsAsync(MapActor mapActor, MapInspectStatsAsk inspectAsk)
    {
        var state = mapActor.State;
        return Task.FromResult(state is null ? new MapInspectStatsAnswer { Ok = false } : state.Engine.HandleInspectStatsAsk(inspectAsk));
    }

    /*
     功能：（Game.MapManager -> Game.MapActor）创建指定公共地图的一条新分线实例，写入本地分线索引表并初始化对应 MapActor。
     */
    private async Task<MapLineRecord?> CreatePublicLineAsync(int mapId, int lineId)
    {
        // 1. 校验地图配置存在并分配全局唯一 MapInstanceId
        var mapConfig = _mmoConfigModule.Tables.TbMapConfig.GetOrDefault(mapId);
        if (mapConfig is null)
        {
            return null;
        }
        var mapInstanceId = await _idService.NextMapInstanceIdAsync();

        // 2. 构建常驻地图世界引擎并登记到全量实例表及按 MapId 分组的分线列表
        var engine = BuildWorldEngine(mapConfig, mapInstanceId, lineId, dungeonId: 0, dungeonType: 0, towerFloor: 0);
        var record = new MapLineRecord
        {
            MapId = mapId,
            LineId = lineId,
            MapInstanceId = mapInstanceId,
            IsDynamic = false
        };
        _instances[mapInstanceId] = record;

        lock (_lineLock)
        {
            if (!_publicLinesByMapId.TryGetValue(mapId, out var lines))
            {
                lines = new List<MapLineRecord>();
                _publicLinesByMapId[mapId] = lines;
            }
            lines.Add(record);
        }

        // 3. 以世界引擎为初始状态同步拉起目标 MapActor 并返回分线记录
        await _actorManager.CallProtoWithInitialStateAsync<MapActorId, MapActorState, MapInitAsk, MapInitAnswer>(
            new MapActorId(mapInstanceId),
            new MapInitAsk
            {
                MapId = mapId,
                MapInstanceId = mapInstanceId,
                LineId = lineId
            },
            new MapActorState(engine));

        return record;
    }

    /*
     功能：（Game.MapManager 内部）装配单地图 3D 世界引擎 MapWorldEngine，绑定面向 Game.PlayerActor 与 Center 的异步回调委托。
     */
    private MapWorldEngine BuildWorldEngine(
        cfg.MapConfig mapConfig,
        long mapInstanceId,
        int lineId,
        int dungeonId,
        int dungeonType,
        int towerFloor)
    {
        return new MapWorldEngine(
            _mmoConfigModule.Tables,
            mapConfig,
            mapInstanceId,
            lineId,
            dungeonId,
            dungeonType,
            towerFloor,
            _idService,
            pushToPlayer: (roleId, pushMessage) => _playerService.PostPushToRole(roleId, pushMessage),
            onKillMonsterReward: (roleId, rewardAsk) => _playerService.PostKillMonsterReward(roleId, rewardAsk),
            onPickDropItem: (roleId, pickAsk) => _playerService.PostPickDropItem(roleId, pickAsk),
            onDungeonClearReward: (roleId, rewardAsk) => _playerService.PostDungeonClearReward(roleId, rewardAsk),
            onArenaSettle: (roleId, settleAsk) => _playerService.PostArenaSettle(roleId, settleAsk),
            reportWorldBossKilled: (bossId, sectorId, killerName) =>
            {
                _cluster.PostCenter((centerRpcClient, callOptions) =>
                    centerRpcClient.WorldBossReportKilledAsync(new CenterWorldBossReportKilledAsk
                    {
                        BossId = bossId,
                        SectorId = sectorId,
                        KillerName = killerName
                    }, callOptions));
            });
    }
}
