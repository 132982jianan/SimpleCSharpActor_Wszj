using cfg;
using Common.Modules.Id;
using Common.Time;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Game.Modules.Map.Engine;

/// <summary>
/// 3D 动作 MMO 场景与四层战斗引擎（运行于单 MapActor 邮箱内，50ms 高精度串行无锁执行）：
/// - 3D 坐标 + 托管 MapCollisionGrid + TeraSrc 九宫格 AOI + SMovement 位移校验；
/// - Numeric(5层+状态引用计数) + Effect(24种原子执行器) + Buff(叠层/互斥/护盾/到期引爆) + SkillPipeline(连招/充能/前摇/弹道/引导/3D几何/陷阱/召唤物)；
/// - 怪物 FSM/Boss AI、仇恨表、掉落归属与统一副本/爬塔/竞技场状态机。
/// </summary>
public sealed class MapWorldEngine
{
    private const int MaxChainDepth = 4;

    private sealed record MapInternalResult(bool Ok, int ErrorCode = 0, string Message = "", IMessage? Resp = null);

    private readonly Tables _tables;
    private readonly MapConfig _mapConfig;
    private readonly IdService _idService;
    private readonly Action<long, IMessage> _pushToPlayer;
    private readonly Action<long, PlayerKillMonsterRewardAsk> _onKillMonsterReward;
    private readonly Action<long, PlayerPickDropItemAsk> _onPickDropItem;
    private readonly Action<long, PlayerDungeonClearRewardAsk> _onDungeonClearReward;
    private readonly Action<long, PlayerArenaSettleAsk> _onArenaSettle;
    private readonly Action<int, int, string> _reportWorldBossKilled;

    public long MapInstanceId { get; }
    public int MapId { get; }
    public int LineId { get; }
    public int DungeonId { get; }
    public int DungeonType { get; }
    public int TowerFloor { get; set; }
    public bool IsCross
    {
        get
        {
            return _mapConfig.IsCross;
        }
    }

    public MapCollisionGrid CollisionGrid { get; }
    public GridAoiManager AoiManager { get; } = new();
    public SceneScheduler Scheduler { get; } = new();
    public Dictionary<long, MapEntity> Entities { get; } = new();
    public List<ActiveSceneZone> ActiveZones { get; } = new();

    private readonly Dictionary<long, long> _monsterRespawnMap = new();
    private int _dungeonStage = 2;
    private int _killedMonsters;
    private int _targetMonsters;
    private long _dungeonEndAtMillis;
    private long _lastStaminaRegenAtMillis;

    public int PlayerCount
    {
        get
        {
            return Entities.Values.Count(entity => entity.EntityType == MapEntityType.EntityPlayer);
        }
    }

    public MapWorldEngine(
        Tables tables,
        MapConfig mapConfig,
        long mapInstanceId,
        int lineId,
        int dungeonId,
        int dungeonType,
        int towerFloor,
        IdService idService,
        Action<long, IMessage> pushToPlayer,
        Action<long, PlayerKillMonsterRewardAsk> onKillMonsterReward,
        Action<long, PlayerPickDropItemAsk> onPickDropItem,
        Action<long, PlayerDungeonClearRewardAsk> onDungeonClearReward,
        Action<long, PlayerArenaSettleAsk> onArenaSettle,
        Action<int, int, string> reportWorldBossKilled)
    {
        _tables = tables;
        _mapConfig = mapConfig;
        MapInstanceId = mapInstanceId;
        MapId = mapConfig.MapId;
        LineId = lineId;
        DungeonId = dungeonId;
        DungeonType = dungeonType;
        TowerFloor = towerFloor;
        _idService = idService;
        _pushToPlayer = pushToPlayer;
        _onKillMonsterReward = onKillMonsterReward;
        _onPickDropItem = onPickDropItem;
        _onDungeonClearReward = onDungeonClearReward;
        _onArenaSettle = onArenaSettle;
        _reportWorldBossKilled = reportWorldBossKilled;

        CollisionGrid = new MapCollisionGrid(mapConfig.Width, mapConfig.Depth, mapConfig.IsSafeZone);
        _dungeonEndAtMillis = GameClock.Global.NowMillis + 300_000L;
        SpawnInitialMonsters();
    }

    public MapEnterResp HandlePlayerJoin(MapPlayerJoinAsk joinAsk)
    {
        var nowMillis = GameClock.Global.NowMillis;
        var (clampedX, clampedY, clampedZ) = CollisionGrid.ClampPosition(joinAsk.PosX, joinAsk.PosZ);
        var playerEntity = new MapEntity
        {
            EntityId = joinAsk.RoleId,
            EntityType = MapEntityType.EntityPlayer,
            ConfigId = joinAsk.Profession,
            Name = joinAsk.Name,
            Level = joinAsk.Level,
            SectorId = joinAsk.SectorId,
            GuildId = joinAsk.GuildId,
            TeamId = joinAsk.TeamId,
            PosX = clampedX,
            PosY = clampedY,
            PosZ = clampedZ,
            Yaw = joinAsk.Yaw,
            SpawnX = _mapConfig.SpawnX,
            SpawnZ = _mapConfig.SpawnZ,
            PkMode = joinAsk.PkMode,
            EvilValue = joinAsk.EvilValue,
            TitleId = joinAsk.TitleId,
            FashionId = joinAsk.FashionId,
            WingLevel = joinAsk.WingLevel,
            MountId = joinAsk.MountId,
            Mounted = joinAsk.Mounted && _mapConfig.AllowMount,
            Stamina = 100,
            LastMoveTimeMillis = nowMillis
        };

        ApplyBaseAttrs(playerEntity, joinAsk.BaseAttrs);
        playerEntity.Hp = joinAsk.Hp > 0 ? Math.Min(joinAsk.Hp, playerEntity.MaxHp) : playerEntity.MaxHp;
        playerEntity.Mp = joinAsk.Mp > 0 ? Math.Min(joinAsk.Mp, playerEntity.MaxMp) : playerEntity.MaxMp;
        playerEntity.IsDead = playerEntity.Hp <= 0;

        foreach (var skillEntry in joinAsk.Skills)
        {
            playerEntity.LearnedSkills[skillEntry.SkillId] = skillEntry.Level;
            if (skillEntry.PassiveEnabled)
            {
                var skillConfig = _tables.TbSkillConfig.GetOrDefault(skillEntry.SkillId);
                if (skillConfig is not null && skillConfig.PassiveBuffs.Count > 0)
                {
                    foreach (var passiveBuffId in skillConfig.PassiveBuffs)
                    {
                        AddBuff(playerEntity, playerEntity, passiveBuffId, 1, 0, nowMillis);
                    }
                }
            }
        }

        // 恢复跨服/重登持久化长效 Buff
        foreach (var savedBuffId in joinAsk.SavedBuffIds)
        {
            AddBuff(playerEntity, playerEntity, savedBuffId, 1, 0, nowMillis);
        }

        Entities[playerEntity.EntityId] = playerEntity;
        var visibleIds = AoiManager.AddEntity(playerEntity.EntityId, MapEntityType.EntityPlayer, playerEntity.PosX, playerEntity.PosZ);

        // 若携带出战宠物，在地图内派生跟随宠物实体
        if (joinAsk.DeployedPetId > 0)
        {
            SpawnPetForPlayer(playerEntity, joinAsk.DeployedPetId, joinAsk.DeployedPetLevel);
        }

        // 广播给视野内其他玩家：本玩家进入视野
        var enterPush = new MapEntityEnterPush();
        enterPush.Entities.Add(playerEntity.ToBrief());
        foreach (var neighborId in visibleIds)
        {
            if (Entities.TryGetValue(neighborId, out var neighbor) && neighbor.EntityType == MapEntityType.EntityPlayer)
            {
                _pushToPlayer(neighbor.EntityId, enterPush);
            }
        }

        var enterResp = new MapEnterResp
        {
            Code = ErrorCode.ErrOk,
            MapId = MapId,
            MapInstanceId = MapInstanceId,
            LineId = LineId,
            IsCross = IsCross,
            IsSafeZone = CollisionGrid.IsSafeZone,
            Self = playerEntity.ToBrief()
        };
        foreach (var neighborId in visibleIds)
        {
            if (Entities.TryGetValue(neighborId, out var neighbor) && !neighbor.IsDead)
            {
                enterResp.Entities.Add(neighbor.ToBrief());
            }
        }

        PushNumericSync(playerEntity, includeFullAttrs: true);
        if (DungeonType > 0)
        {
            _pushToPlayer(playerEntity.EntityId, BuildDungeonStatePush(nowMillis));
        }

        return enterResp;
    }

    public MapPlayerLeaveAnswer HandlePlayerLeave(long roleId)
    {
        if (!Entities.Remove(roleId, out var playerEntity))
        {
            return new MapPlayerLeaveAnswer { Ok = false };
        }

        CancelPendingCasts(playerEntity);
        var neighborIds = AoiManager.RemoveEntity(roleId);
        var leavePush = new MapEntityLeavePush();
        leavePush.EntityIds.Add(roleId);

        // 同步销毁该玩家的召唤物/出战宠物
        var ownedSummons = Entities.Values
            .Where(entity => entity.EntityType == MapEntityType.EntitySummon && entity.OwnerEntityId == roleId)
            .Select(entity => entity.EntityId)
            .ToList();
        foreach (var summonId in ownedSummons)
        {
            Entities.Remove(summonId);
            AoiManager.RemoveEntity(summonId);
            leavePush.EntityIds.Add(summonId);
        }

        foreach (var neighborId in neighborIds)
        {
            if (Entities.TryGetValue(neighborId, out var neighbor) && neighbor.EntityType == MapEntityType.EntityPlayer)
            {
                _pushToPlayer(neighbor.EntityId, leavePush);
            }
        }

        var answer = new MapPlayerLeaveAnswer
        {
            Ok = true,
            PosX = playerEntity.PosX,
            PosY = playerEntity.PosY,
            PosZ = playerEntity.PosZ,
            Yaw = playerEntity.Yaw,
            Hp = playerEntity.Hp,
            Mp = playerEntity.Mp
        };
        answer.SavedBuffIds.AddRange(playerEntity.Buffs.ExportPersistentBuffIds());
        return answer;
    }

    public MapMoveAnswer HandleMoveAsk(MapMoveAsk moveAsk)
    {
        if (!Entities.TryGetValue(moveAsk.RoleId, out var playerEntity))
        {
            return new MapMoveAnswer { Ok = false };
        }
        var result = HandleMove(playerEntity, moveAsk.Req ?? new MapMoveReq(), GameClock.Global.NowMillis);
        return new MapMoveAnswer { Ok = result.Ok, Resp = result.Resp as MapMoveResp };
    }

    public MapUseSkillAnswer HandleUseSkillAsk(MapUseSkillAsk skillAsk)
    {
        if (!Entities.TryGetValue(skillAsk.RoleId, out var playerEntity))
        {
            return new MapUseSkillAnswer { Ok = false };
        }
        var result = HandleUseSkill(playerEntity, skillAsk.Req ?? new MapUseSkillReq(), GameClock.Global.NowMillis);
        return new MapUseSkillAnswer { Ok = result.Ok, Resp = result.Resp as MapUseSkillResp };
    }

    public MapDodgeRollAnswer HandleDodgeRollAsk(MapDodgeRollAsk dodgeAsk)
    {
        if (!Entities.TryGetValue(dodgeAsk.RoleId, out var playerEntity))
        {
            return new MapDodgeRollAnswer { Ok = false };
        }
        var result = HandleDodgeRoll(playerEntity, dodgeAsk.Req ?? new MapDodgeRollReq(), GameClock.Global.NowMillis);
        return new MapDodgeRollAnswer { Ok = result.Ok, Resp = result.Resp as MapDodgeRollResp };
    }

    public MapInterruptSkillAnswer HandleInterruptSkillAsk(MapInterruptSkillAsk interruptAsk)
    {
        if (!Entities.TryGetValue(interruptAsk.RoleId, out var playerEntity))
        {
            return new MapInterruptSkillAnswer { Ok = false };
        }
        var result = HandleInterruptSkill(playerEntity);
        return new MapInterruptSkillAnswer { Ok = result.Ok, Resp = result.Resp as MapInterruptSkillResp };
    }

    public MapPickDropAnswer HandlePickDropAsk(MapPickDropAsk pickAsk)
    {
        if (!Entities.TryGetValue(pickAsk.RoleId, out var playerEntity))
        {
            return new MapPickDropAnswer { Ok = false };
        }
        var result = HandlePickDrop(playerEntity, pickAsk.Req ?? new MapPickItemReq(), GameClock.Global.NowMillis);
        return new MapPickDropAnswer { Ok = result.Ok, Resp = result.Resp as MapPickItemResp };
    }

    public MapRespawnAnswer HandleRespawnAsk(MapRespawnAsk respawnAsk)
    {
        if (!Entities.TryGetValue(respawnAsk.RoleId, out var playerEntity))
        {
            return new MapRespawnAnswer { Ok = false };
        }
        var result = HandleRespawn(playerEntity, respawnAsk.Req ?? new MapRespawnReq());
        return new MapRespawnAnswer { Ok = result.Ok, Resp = result.Resp as MapRespawnResp };
    }

    public MapSetPkModeAnswer HandleSetPkModeAsk(MapSetPkModeAsk pkAsk)
    {
        if (!Entities.TryGetValue(pkAsk.RoleId, out var playerEntity))
        {
            return new MapSetPkModeAnswer { Ok = false };
        }
        var result = HandleSetPkMode(playerEntity, pkAsk.Req ?? new MapSetPkModeReq());
        return new MapSetPkModeAnswer { Ok = result.Ok, Resp = result.Resp as MapSetPkModeResp };
    }

    public MapDropItemAnswer HandleDropItemAsk(MapDropItemAsk dropAsk)
    {
        if (!Entities.TryGetValue(dropAsk.RoleId, out var playerEntity))
        {
            return new MapDropItemAnswer { Ok = false };
        }
        var result = HandleDropItemToGround(playerEntity, dropAsk.ItemId, dropAsk.Count, GameClock.Global.NowMillis);
        return new MapDropItemAnswer { Ok = result.Ok };
    }

    public MapSyncAttrsAnswer HandleSyncAttrsAsk(MapSyncAttrsAsk syncAsk)
    {
        if (!Entities.TryGetValue(syncAsk.RoleId, out var playerEntity))
        {
            return new MapSyncAttrsAnswer { Ok = false };
        }
        var result = HandleSyncAttrs(playerEntity, syncAsk.Attrs);
        return new MapSyncAttrsAnswer { Ok = result.Ok };
    }

    public MapNearbyChatAnswer HandleNearbyChatAsk(MapNearbyChatAsk chatAsk)
    {
        if (!Entities.TryGetValue(chatAsk.RoleId, out var playerEntity) || chatAsk.Message is null)
        {
            return new MapNearbyChatAnswer { Ok = false };
        }
        var result = HandleNearbyChat(playerEntity, chatAsk.Message);
        return new MapNearbyChatAnswer { Ok = result.Ok };
    }

    public MapGmSpawnMonsterAnswer HandleGmSpawnMonsterAsk(MapGmSpawnMonsterAsk spawnAsk)
    {
        if (!Entities.TryGetValue(spawnAsk.RoleId, out var playerEntity))
        {
            return new MapGmSpawnMonsterAnswer { Ok = false, Message = "当前未进入地图" };
        }
        var result = HandleGmSpawnMonster(playerEntity, spawnAsk.MonsterId);
        return new MapGmSpawnMonsterAnswer { Ok = result.Ok, Message = result.Message };
    }

    public MapGmAddBuffAnswer HandleGmAddBuffAsk(MapGmAddBuffAsk buffAsk)
    {
        if (!Entities.TryGetValue(buffAsk.RoleId, out var playerEntity))
        {
            return new MapGmAddBuffAnswer { Ok = false, Message = "当前未进入地图" };
        }
        var result = HandleGmAddBuff(playerEntity, buffAsk.BuffId, GameClock.Global.NowMillis);
        return new MapGmAddBuffAnswer { Ok = result.Ok, Message = result.Message };
    }

    public MapMountToggleAnswer HandleMountToggleAsk(MapMountToggleAsk mountAsk)
    {
        if (!Entities.TryGetValue(mountAsk.RoleId, out var playerEntity))
        {
            return new MapMountToggleAnswer { Ok = false, ErrorCode = (int)ErrorCode.MapNotInScene };
        }
        var result = HandleMountToggle(playerEntity, mountAsk.Mounted, mountAsk.MountId);
        return new MapMountToggleAnswer { Ok = result.Ok, ErrorCode = result.ErrorCode };
    }

    public MapInspectStatsAnswer HandleInspectStatsAsk(MapInspectStatsAsk inspectAsk)
    {
        if (!Entities.TryGetValue(inspectAsk.RoleId, out var playerEntity))
        {
            return new MapInspectStatsAnswer { Ok = false, Message = "当前未进入地图" };
        }
        var result = HandleInspectStats(playerEntity);
        return new MapInspectStatsAnswer { Ok = result.Ok, Message = result.Message };
    }

    public void Tick(long nowMillis)
    {
        Scheduler.Tick(nowMillis);

        // 1. 耐力与主城自然回血回蓝（每秒一次）
        if (nowMillis - _lastStaminaRegenAtMillis >= 1000L)
        {
            _lastStaminaRegenAtMillis = nowMillis;
            foreach (var entity in Entities.Values)
            {
                if (entity.EntityType == MapEntityType.EntityPlayer && !entity.IsDead)
                {
                    if (entity.Stamina < 100)
                    {
                        entity.Stamina = Math.Min(100, entity.Stamina + 15);
                    }
                    if (CollisionGrid.IsSafeZone && (entity.Hp < entity.MaxHp || entity.Mp < entity.MaxMp))
                    {
                        entity.Hp = Math.Min(entity.MaxHp, entity.Hp + Math.Max(20, entity.MaxHp / 15));
                        entity.Mp = Math.Min(entity.MaxMp, entity.Mp + Math.Max(15, entity.MaxMp / 15));
                        BroadcastEntityStat(entity);
                    }
                }
            }
        }

        // 2. Buff 周期 Tick 与自然到期引爆
        var entitySnapshot = Entities.Values.ToList();
        foreach (var entity in entitySnapshot)
        {
            if (entity.EntityType == MapEntityType.EntityDrop)
            {
                if (entity.ExpireAtMillis > 0L && entity.ExpireAtMillis <= nowMillis)
                {
                    RemoveSimpleEntity(entity.EntityId);
                }
                continue;
            }
            TickEntityBuffs(entity, nowMillis);
        }

        // 3. 持续区域与地面触发陷阱 Tick
        TickActiveZones(nowMillis);

        // 4. 怪物与召唤物 AI（每 200ms 思考一次）
        foreach (var entity in entitySnapshot)
        {
            if (entity.IsDead)
            {
                if (entity.EntityType == MapEntityType.EntityMonster && entity.RespawnAtMillis > 0L && entity.RespawnAtMillis <= nowMillis)
                {
                    RespawnMonster(entity);
                }
                continue;
            }

            if (entity.EntityType == MapEntityType.EntitySummon && entity.ExpireAtMillis > 0L && entity.ExpireAtMillis <= nowMillis)
            {
                RemoveSimpleEntity(entity.EntityId);
                continue;
            }

            if ((entity.EntityType == MapEntityType.EntityMonster && !entity.IsDummy) || entity.EntityType == MapEntityType.EntitySummon)
            {
                if (nowMillis >= entity.NextAiThinkAtMillis)
                {
                    entity.NextAiThinkAtMillis = nowMillis + 250L;
                    TickAiEntity(entity, nowMillis);
                }
            }
        }
    }

    // ==================== 移动与九宫格 AOI ====================

    private MapInternalResult HandleMove(MapEntity playerEntity, MapMoveReq moveReq, long nowMillis)
    {
        if (playerEntity.IsDead)
        {
            return BuildActionResp(new MapMoveResp { Code = ErrorCode.CombatDead });
        }
        if (playerEntity.Numerics.HasState(NumericType.StateStun) || playerEntity.Numerics.HasState(NumericType.StateRoot))
        {
            PushCorrectPos(playerEntity, "控场状态禁止移动");
            return BuildActionResp(new MapMoveResp
            {
                Code = ErrorCode.CombatControlled,
                Pos = new Vector3Proto { X = playerEntity.PosX, Y = playerEntity.PosY, Z = playerEntity.PosZ },
                Yaw = playerEntity.Yaw
            });
        }

        // 移动自动打断可移动打断的引导技能
        if (playerEntity.ActiveChannelTaskId > 0L)
        {
            CancelPendingCasts(playerEntity);
        }

        var targetX = moveReq.TargetPos?.X ?? playerEntity.PosX;
        var targetZ = moveReq.TargetPos?.Z ?? playerEntity.PosZ;
        var (rayX, rayY, rayZ, hitWall) = CollisionGrid.RaycastWalkable(playerEntity.PosX, playerEntity.PosZ, targetX, targetZ);

        // 服务端防超速校验（放宽合理网络抖动窗口）
        var elapsedSec = Math.Clamp((nowMillis - playerEntity.LastMoveTimeMillis) / 1000f, 0.1f, 2.5f);
        var maxStepDist = (playerEntity.MoveSpeedCmPerSec / 100f) * elapsedSec * 2.2f + 2.5f;
        var moveDist = HorizontalDistance(playerEntity.PosX, playerEntity.PosZ, rayX, rayZ);
        if (moveDist > maxStepDist)
        {
            var ratio = maxStepDist / moveDist;
            rayX = playerEntity.PosX + (rayX - playerEntity.PosX) * ratio;
            rayZ = playerEntity.PosZ + (rayZ - playerEntity.PosZ) * ratio;
            rayY = CollisionGrid.SampleHeight(rayX, rayZ);
            hitWall = true;
        }

        MoveEntityAndSyncAoi(playerEntity, rayX, rayY, rayZ, moveReq.Yaw, moving: !moveReq.StopMove, moveSource: 0);
        playerEntity.LastMoveTimeMillis = nowMillis;
        if (hitWall)
        {
            PushCorrectPos(playerEntity, "地形阻挡或速度纠偏");
        }

        return BuildActionResp(new MapMoveResp
        {
            Code = ErrorCode.ErrOk,
            Pos = new Vector3Proto { X = playerEntity.PosX, Y = playerEntity.PosY, Z = playerEntity.PosZ },
            Yaw = playerEntity.Yaw
        });
    }

    private void MoveEntityAndSyncAoi(
        MapEntity entity,
        float newX,
        float newY,
        float newZ,
        float newYaw,
        bool moving,
        int moveSource)
    {
        entity.PosX = newX;
        entity.PosY = newY;
        entity.PosZ = newZ;
        entity.Yaw = newYaw;

        var (gridChanged, enteredIds, leftIds) = AoiManager.MoveEntity(entity.EntityId, newX, newZ);
        if (gridChanged)
        {
            if (leftIds.Count > 0)
            {
                var leaveSelfPush = new MapEntityLeavePush();
                leaveSelfPush.EntityIds.Add(entity.EntityId);
                var leaveOthersForSelf = new MapEntityLeavePush();
                foreach (var leftId in leftIds)
                {
                    leaveOthersForSelf.EntityIds.Add(leftId);
                    if (Entities.TryGetValue(leftId, out var leftEntity) && leftEntity.EntityType == MapEntityType.EntityPlayer)
                    {
                        _pushToPlayer(leftEntity.EntityId, leaveSelfPush);
                    }
                }
                if (entity.EntityType == MapEntityType.EntityPlayer)
                {
                    _pushToPlayer(entity.EntityId, leaveOthersForSelf);
                }
            }

            if (enteredIds.Count > 0)
            {
                var enterSelfPush = new MapEntityEnterPush();
                enterSelfPush.Entities.Add(entity.ToBrief());
                var enterOthersForSelf = new MapEntityEnterPush();
                foreach (var enteredId in enteredIds)
                {
                    if (!Entities.TryGetValue(enteredId, out var enteredEntity))
                    {
                        continue;
                    }
                    enterOthersForSelf.Entities.Add(enteredEntity.ToBrief());
                    if (enteredEntity.EntityType == MapEntityType.EntityPlayer)
                    {
                        _pushToPlayer(enteredEntity.EntityId, enterSelfPush);
                    }
                }
                if (entity.EntityType == MapEntityType.EntityPlayer && enterOthersForSelf.Entities.Count > 0)
                {
                    _pushToPlayer(entity.EntityId, enterOthersForSelf);
                }
            }
        }

        var movePush = new MapMovePush
        {
            EntityId = entity.EntityId,
            Pos = new Vector3Proto { X = newX, Y = newY, Z = newZ },
            Yaw = newYaw,
            Moving = moving,
            MoveSource = moveSource
        };
        BroadcastToNearbyPlayers(entity, movePush, includeSelf: moveSource != 0);
    }

    // ==================== 四层战斗技能管线与闪避翻滚 ====================

    private MapInternalResult HandleDodgeRoll(MapEntity playerEntity, MapDodgeRollReq dodgeReq, long nowMillis)
    {
        if (playerEntity.IsDead)
        {
            return BuildActionResp(new MapDodgeRollResp { Code = ErrorCode.CombatDead });
        }
        if (playerEntity.Numerics.HasState(NumericType.StateStun) || playerEntity.Numerics.HasState(NumericType.StateRoot))
        {
            return BuildActionResp(new MapDodgeRollResp { Code = ErrorCode.CombatControlled });
        }
        if (nowMillis < playerEntity.DodgeReadyAtMillis)
        {
            return BuildActionResp(new MapDodgeRollResp { Code = ErrorCode.CombatSkillInCooldown });
        }

        var staminaCost = _tables.TbGlobalConfig.Data.DodgeStaminaCost;
        if (playerEntity.Stamina < staminaCost)
        {
            return BuildActionResp(new MapDodgeRollResp { Code = ErrorCode.CombatStaminaNotEnough });
        }

        playerEntity.Stamina -= staminaCost;
        playerEntity.DodgeReadyAtMillis = nowMillis + _tables.TbGlobalConfig.Data.DodgeCooldownMs;
        if (playerEntity.Mounted)
        {
            playerEntity.Mounted = false;
            BroadcastEntityStat(playerEntity);
        }

        var rollDist = 5.5f;
        var targetX = playerEntity.PosX + MathF.Sin(dodgeReq.Yaw) * rollDist;
        var targetZ = playerEntity.PosZ + MathF.Cos(dodgeReq.Yaw) * rollDist;
        var (endX, endY, endZ, _) = CollisionGrid.RaycastWalkable(playerEntity.PosX, playerEntity.PosZ, targetX, targetZ);

        // 赋予 450ms 动作翻滚无敌帧 Buff（ID 1001）
        AddBuff(playerEntity, playerEntity, 1001, 1, 450, nowMillis);
        MoveEntityAndSyncAoi(playerEntity, endX, endY, endZ, dodgeReq.Yaw, moving: false, moveSource: 1);

        return BuildActionResp(new MapDodgeRollResp
        {
            Code = ErrorCode.ErrOk,
            EndPos = new Vector3Proto { X = endX, Y = endY, Z = endZ },
            ReadyAtMillis = playerEntity.DodgeReadyAtMillis,
            RemainStamina = playerEntity.Stamina
        });
    }

    private MapInternalResult HandleInterruptSkill(MapEntity playerEntity)
    {
        CancelPendingCasts(playerEntity);
        return BuildActionResp(new MapInterruptSkillResp { Code = ErrorCode.ErrOk });
    }

    private MapInternalResult HandleUseSkill(MapEntity caster, MapUseSkillReq skillReq, long nowMillis)
    {
        if (caster.IsDead)
        {
            return BuildActionResp(new MapUseSkillResp { Code = ErrorCode.CombatDead });
        }

        var baseSkillId = skillReq.SkillId;
        if (caster.EntityType == MapEntityType.EntityPlayer && !caster.LearnedSkills.ContainsKey(baseSkillId))
        {
            return BuildActionResp(new MapUseSkillResp { Code = ErrorCode.CombatSkillNotLearned });
        }

        // 解析连招窗口子段
        var effectiveSkillId = baseSkillId;
        var isComboSub = false;
        if (caster.ComboWindows.TryGetValue(baseSkillId, out var comboWindow) && comboWindow.ExpireAtMillis >= nowMillis)
        {
            effectiveSkillId = comboWindow.NextSkillId;
            isComboSub = true;
        }

        var skillConfig = _tables.TbSkillConfig.GetOrDefault(effectiveSkillId);
        if (skillConfig is null)
        {
            return BuildActionResp(new MapUseSkillResp { Code = ErrorCode.ErrConfigNotFound });
        }

        // 控制状态与豁免校验
        if (caster.Numerics.HasState(NumericType.StateStun) && !skillConfig.AllowInStun)
        {
            return BuildActionResp(new MapUseSkillResp { Code = ErrorCode.CombatControlled });
        }
        if (caster.Numerics.HasState(NumericType.StateSilence) && skillConfig.Category != 1 && !skillConfig.AllowInSilence)
        {
            return BuildActionResp(new MapUseSkillResp { Code = ErrorCode.CombatControlled });
        }
        if (caster.Numerics.HasState(NumericType.StateDisarm) && skillConfig.Category == 1)
        {
            return BuildActionResp(new MapUseSkillResp { Code = ErrorCode.CombatControlled });
        }
        if (caster.ActiveChannelTaskId > 0L)
        {
            return BuildActionResp(new MapUseSkillResp { Code = ErrorCode.CombatChanneling });
        }

        // 蓝量消耗校验
        if (caster.EntityType == MapEntityType.EntityPlayer && skillConfig.MpCost > 0 && caster.Mp < skillConfig.MpCost)
        {
            return BuildActionResp(new MapUseSkillResp { Code = ErrorCode.CombatMpNotEnough });
        }

        // 冷却或充能校验（连招子段绕过基础技能 CD）
        var cdrPct = Math.Min(500L, Math.Max(0L, caster.Numerics.GetFinal(NumericType.CdrPct)));
        long readyAtMillis = nowMillis;
        if (!isComboSub)
        {
            if (skillConfig.MaxCharges > 1)
            {
                var (charges, nextRecover) = GetAndRefreshCharges(caster, skillConfig, nowMillis, cdrPct);
                if (charges <= 0)
                {
                    return BuildActionResp(new MapUseSkillResp { Code = ErrorCode.CombatSkillNoCharges });
                }
                var recoverMs = (long)(skillConfig.ChargeRecoverMs * (1000L - cdrPct) / 1000L);
                var newNextRecover = charges == skillConfig.MaxCharges ? nowMillis + recoverMs : nextRecover;
                caster.SkillCharges[baseSkillId] = (charges - 1, newNextRecover);
                readyAtMillis = newNextRecover;
            }
            else if (skillConfig.CdMs > 0)
            {
                if (caster.SkillCooldowns.TryGetValue(baseSkillId, out var cdReady) && cdReady > nowMillis)
                {
                    return BuildActionResp(new MapUseSkillResp { Code = ErrorCode.CombatSkillInCooldown, ReadyAtMillis = cdReady });
                }
                var actualCdMs = (long)(skillConfig.CdMs * (1000L - cdrPct) / 1000L);
                readyAtMillis = nowMillis + actualCdMs;
                caster.SkillCooldowns[baseSkillId] = readyAtMillis;
            }
        }

        // 扣除法力并自动下马
        if (caster.EntityType == MapEntityType.EntityPlayer && skillConfig.MpCost > 0)
        {
            caster.Mp = Math.Max(0, caster.Mp - skillConfig.MpCost);
            BroadcastEntityStat(caster);
        }
        if (caster.Mounted)
        {
            caster.Mounted = false;
            BroadcastEntityStat(caster);
        }

        // 推进连招窗口
        var nextComboSkillId = 0;
        var nextComboExpireAt = 0L;
        if (skillConfig.ComboNextSkillId > 0 && skillConfig.ComboWindowMs > 0)
        {
            nextComboSkillId = skillConfig.ComboNextSkillId;
            nextComboExpireAt = nowMillis + skillConfig.ComboWindowMs;
            caster.ComboWindows[baseSkillId] = (nextComboSkillId, nextComboExpireAt);
        }
        else
        {
            caster.ComboWindows.Remove(baseSkillId);
        }

        var castPosX = skillReq.CastPos is not null ? skillReq.CastPos.X : caster.PosX;
        var castPosZ = skillReq.CastPos is not null ? skillReq.CastPos.Z : caster.PosZ;
        var castYaw = skillReq.CastYaw;
        if (skillReq.TargetEntityId > 0L && Entities.TryGetValue(skillReq.TargetEntityId, out var lockedTarget))
        {
            castPosX = lockedTarget.PosX;
            castPosZ = lockedTarget.PosZ;
            castYaw = MathF.Atan2(lockedTarget.PosX - caster.PosX, lockedTarget.PosZ - caster.PosZ);
        }
        caster.Yaw = castYaw;

        // 调度：瞬发 / 前摇 / 弹道 / 引导
        var flyDelayMs = 0;
        if (skillConfig.FlySpeed > 0.1f)
        {
            var dist = MathF.Max(1f, HorizontalDistance(caster.PosX, caster.PosZ, castPosX, castPosZ));
            flyDelayMs = (int)Math.Clamp(dist / skillConfig.FlySpeed * 1000f, 50f, 2000f);
        }

        var totalDelayMs = skillConfig.ActionTimeMs + flyDelayMs;
        if (skillConfig.ChannelDurationMs > 0 && skillConfig.ChannelTickMs > 0)
        {
            BroadcastSkillCast(caster, skillConfig, skillReq.TargetEntityId, castPosX, castPosZ, castYaw, Array.Empty<SkillHitEntry>());
            StartChannelSkill(caster, skillConfig, skillReq.TargetEntityId, castPosX, castPosZ, castYaw, nowMillis);
        }
        else if (totalDelayMs > 0)
        {
            BroadcastSkillCast(caster, skillConfig, skillReq.TargetEntityId, castPosX, castPosZ, castYaw, Array.Empty<SkillHitEntry>());
            if (flyDelayMs > 0)
            {
                BroadcastToNearbyPlayers(caster, new MapSkillEffectPush
                {
                    CasterEntityId = caster.EntityId,
                    SkillId = skillConfig.Id,
                    EffectKind = "projectile",
                    StartPos = new Vector3Proto { X = caster.PosX, Y = caster.PosY + 1f, Z = caster.PosZ },
                    EndPos = new Vector3Proto { X = castPosX, Y = 1f, Z = castPosZ },
                    DurationMs = flyDelayMs
                }, includeSelf: true);
            }

            caster.ActiveCastTaskId = Scheduler.ScheduleAt(nowMillis + totalDelayMs, () =>
            {
                caster.ActiveCastTaskId = 0L;
                if (caster.IsDead || !Entities.ContainsKey(caster.EntityId))
                {
                    return;
                }
                var delayedHits = ExecuteSkillHit(caster, skillConfig, skillReq.TargetEntityId, castPosX, castPosZ, castYaw, GameClock.Global.NowMillis);
                if (delayedHits.Count > 0)
                {
                    var effectPush = new MapSkillEffectPush
                    {
                        CasterEntityId = caster.EntityId,
                        SkillId = skillConfig.Id,
                        EffectKind = flyDelayMs > 0 ? "projectile_hit" : "windup_hit",
                        EndPos = new Vector3Proto { X = castPosX, Y = 0f, Z = castPosZ }
                    };
                    effectPush.Hits.AddRange(delayedHits);
                    BroadcastToNearbyPlayers(caster, effectPush, includeSelf: true);
                }
            });
        }
        else
        {
            var instantHits = ExecuteSkillHit(caster, skillConfig, skillReq.TargetEntityId, castPosX, castPosZ, castYaw, nowMillis);
            BroadcastSkillCast(caster, skillConfig, skillReq.TargetEntityId, castPosX, castPosZ, castYaw, instantHits);
        }

        return BuildActionResp(new MapUseSkillResp
        {
            Code = ErrorCode.ErrOk,
            SkillId = skillConfig.Id,
            ReadyAtMillis = readyAtMillis,
            ComboNextSkillId = nextComboSkillId,
            ComboExpireAtMillis = nextComboExpireAt
        });
    }

    private void StartChannelSkill(
        MapEntity caster,
        SkillConfig skillConfig,
        long targetEntityId,
        float castPosX,
        float castPosZ,
        float castYaw,
        long startMillis)
    {
        var endMillis = startMillis + skillConfig.ChannelDurationMs;
        void ScheduleNextTick(long tickTime)
        {
            caster.ActiveChannelTaskId = Scheduler.ScheduleAt(tickTime, () =>
            {
                if (caster.IsDead || !Entities.ContainsKey(caster.EntityId))
                {
                    caster.ActiveChannelTaskId = 0L;
                    return;
                }
                var hits = ExecuteSkillHit(caster, skillConfig, targetEntityId, castPosX, castPosZ, castYaw, tickTime);
                var tickPush = new MapSkillEffectPush
                {
                    CasterEntityId = caster.EntityId,
                    SkillId = skillConfig.Id,
                    EffectKind = "channel_tick",
                    EndPos = new Vector3Proto { X = caster.PosX, Y = caster.PosY, Z = caster.PosZ }
                };
                tickPush.Hits.AddRange(hits);
                BroadcastToNearbyPlayers(caster, tickPush, includeSelf: true);

                var nextTick = tickTime + skillConfig.ChannelTickMs;
                if (nextTick <= endMillis)
                {
                    ScheduleNextTick(nextTick);
                }
                else
                {
                    caster.ActiveChannelTaskId = 0L;
                    BroadcastToNearbyPlayers(caster, new MapSkillEffectPush
                    {
                        CasterEntityId = caster.EntityId,
                        SkillId = skillConfig.Id,
                        EffectKind = "channel_end"
                    }, includeSelf: true);
                }
            });
        }
        ScheduleNextTick(startMillis + skillConfig.ChannelTickMs);
    }

    private List<SkillHitEntry> ExecuteSkillHit(
        MapEntity caster,
        SkillConfig skillConfig,
        long targetEntityId,
        float castPosX,
        float castPosZ,
        float castYaw,
        long nowMillis)
    {
        var hitEntries = new List<SkillHitEntry>();

        // 1. SelfEffects 与 SelfBuffs
        foreach (var selfEffectId in skillConfig.SelfEffects)
        {
            ExecuteEffectById(caster, caster, skillConfig.Id, selfEffectId, targetEntityId, castPosX, castPosZ, 1, 0L, 0, nowMillis, hitEntries);
        }
        foreach (var selfBuffId in skillConfig.SelfBuffs)
        {
            AddBuff(caster, caster, selfBuffId, 1, 0, nowMillis);
        }

        // 2. 3D 几何选目标
        var selectedTargets = SelectTargets(caster, skillConfig, targetEntityId, castPosX, castPosZ, castYaw);
        foreach (var target in selectedTargets)
        {
            foreach (var targetEffectId in skillConfig.TargetEffects)
            {
                ExecuteEffectById(caster, target, skillConfig.Id, targetEffectId, targetEntityId, castPosX, castPosZ, 1, 0L, 0, nowMillis, hitEntries);
            }
            foreach (var targetBuffId in skillConfig.TargetBuffs)
            {
                AddBuff(caster, target, targetBuffId, 1, 0, nowMillis);
            }
        }

        return hitEntries;
    }

    private List<MapEntity> SelectTargets(
        MapEntity caster,
        SkillConfig skillConfig,
        long lockedTargetId,
        float castPosX,
        float castPosZ,
        float castYaw)
    {
        var results = new List<MapEntity>();
        var maxTargets = Math.Max(1, skillConfig.MaxTargets);

        if (skillConfig.SelectShape == 1)
        {
            results.Add(caster);
            return results;
        }
        if (skillConfig.SelectShape == 2)
        {
            if (lockedTargetId > 0L && Entities.TryGetValue(lockedTargetId, out var locked) && IsValidFactionTarget(caster, locked, skillConfig.TargetFaction))
            {
                if (HorizontalDistance(caster.PosX, caster.PosZ, locked.PosX, locked.PosZ) <= skillConfig.CastRange + 2.5f)
                {
                    results.Add(locked);
                }
            }
            else if (skillConfig.TargetFaction == 2 || skillConfig.TargetFaction == 4)
            {
                results.Add(caster);
            }
            else
            {
                var nearest = Entities.Values
                    .Where(entity => IsValidFactionTarget(caster, entity, skillConfig.TargetFaction))
                    .Where(entity => HorizontalDistance(caster.PosX, caster.PosZ, entity.PosX, entity.PosZ) <= skillConfig.CastRange + 1.5f)
                    .OrderBy(entity => HorizontalDistance(caster.PosX, caster.PosZ, entity.PosX, entity.PosZ))
                    .FirstOrDefault();
                if (nearest is not null)
                {
                    results.Add(nearest);
                }
            }
            return results;
        }

        var shapeArgs = (skillConfig.ShapeParams ?? string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries);
        var param1 = shapeArgs.Length >= 1 && float.TryParse(shapeArgs[0], out var parsed1) ? parsed1 : MathF.Max(4f, skillConfig.CastRange);
        var param2 = shapeArgs.Length >= 2 && float.TryParse(shapeArgs[1], out var parsed2) ? parsed2 : 120f;

        var originX = skillConfig.SelectShape == 4 ? castPosX : caster.PosX;
        var originZ = skillConfig.SelectShape == 4 ? castPosZ : caster.PosZ;
        var dirX = MathF.Sin(castYaw);
        var dirZ = MathF.Cos(castYaw);

        foreach (var candidate in Entities.Values)
        {
            if (!IsValidFactionTarget(caster, candidate, skillConfig.TargetFaction))
            {
                continue;
            }
            var dx = candidate.PosX - originX;
            var dz = candidate.PosZ - originZ;
            var dist = MathF.Sqrt(dx * dx + dz * dz);

            var matched = skillConfig.SelectShape switch
            {
                3 or 4 or 8 => dist <= param1,
                5 => dist <= param1 && (dist < 0.2f || MathF.Acos(Math.Clamp((dx * dirX + dz * dirZ) / dist, -1f, 1f)) * (180f / MathF.PI) <= param2 * 0.5f),
                6 => (dx * dirX + dz * dirZ) is var forward && forward >= 0f && forward <= param1 && MathF.Abs(dx * dirZ - dz * dirX) <= param2,
                7 => dist >= param1 && dist <= param2,
                _ => dist <= param1
            };

            if (matched)
            {
                results.Add(candidate);
                if (results.Count >= maxTargets)
                {
                    break;
                }
            }
        }

        return results;
    }

    // ==================== 24 种原子 Effect 执行器 ====================

    private Action? ExecuteEffectById(
        MapEntity caster,
        MapEntity target,
        int skillId,
        int effectId,
        long skillTargetId,
        float castPosX,
        float castPosZ,
        int buffLayer,
        long buffInstanceId,
        int chainDepth,
        long nowMillis,
        List<SkillHitEntry> outHits)
    {
        var effectConfig = _tables.TbEffectConfig.GetOrDefault(effectId);
        if (effectConfig is null)
        {
            return null;
        }

        var tokens = (effectConfig.EffectParams ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        switch (effectConfig.EffectType.Trim().ToUpperInvariant())
        {
            case "MODIFY_NUMERIC":
                if (tokens.Length >= 3 && NumericContainer.TryParseNumericType(tokens[0], out var numericType) && long.TryParse(tokens[2], out var deltaVal))
                {
                    var layer = tokens[1].ToUpperInvariant() switch
                    {
                        "PCT" => NumericLayer.Pct,
                        "FINAL_ADD" => NumericLayer.FinalAdd,
                        "FINAL_PCT" => NumericLayer.FinalPct,
                        _ => NumericLayer.Add
                    };
                    var revert = target.Numerics.ModifyLayer(numericType, layer, deltaVal * Math.Max(1, buffLayer));
                    PushNumericSync(target, includeFullAttrs: false);
                    return () =>
                    {
                        revert();
                        PushNumericSync(target, includeFullAttrs: false);
                    };
                }
                return null;

            case "SET_STATE_FLAG":
                if (tokens.Length >= 2 && NumericContainer.TryParseNumericType(tokens[0], out var stateType) && int.TryParse(tokens[1], out var refDelta))
                {
                    var revert = target.Numerics.ModifyStateFlag(stateType, refDelta);
                    if (stateType == NumericType.StateStun || stateType == NumericType.StateSilence)
                    {
                        CancelPendingCasts(target);
                    }
                    PushNumericSync(target, includeFullAttrs: false);
                    return () =>
                    {
                        revert();
                        PushNumericSync(target, includeFullAttrs: false);
                    };
                }
                return null;

            case "DAMAGE_CALC":
                {
                    var dmgType = tokens.Length > 0 ? tokens[0].ToUpperInvariant() : "PHYS";
                    var coef = tokens.Length > 1 && int.TryParse(tokens[1], out var c) ? c : 1000;
                    var flat = tokens.Length > 2 && int.TryParse(tokens[2], out var f) ? f : 0;
                    var bonusCrit = tokens.Length > 3 && int.TryParse(tokens[3], out var bc) ? bc : 0;
                    var ignoreArmor = tokens.Length > 4 && int.TryParse(tokens[4], out var ia) ? ia : 0;
                    var lifesteal = tokens.Length > 5 && int.TryParse(tokens[5], out var ls) ? ls : 0;
                    var executePerLost = tokens.Length > 6 && int.TryParse(tokens[6], out var ep) ? ep : 0;
                    var executeCritBelow = tokens.Length > 7 && int.TryParse(tokens[7], out var ec) ? ec : 0;
                    SettleDamage(caster, target, skillId, dmgType, coef * Math.Max(1, buffLayer), flat * Math.Max(1, buffLayer), bonusCrit, ignoreArmor, lifesteal, executePerLost, executeCritBelow, chainDepth, nowMillis, outHits);
                    return null;
                }

            case "DAMAGE_PERCENT_HP":
                {
                    var pct = tokens.Length > 1 && int.TryParse(tokens[1], out var p) ? p : 50;
                    var cap = tokens.Length > 2 && int.TryParse(tokens[2], out var cp) ? cp : 2000;
                    var dmgType = tokens.Length > 3 ? tokens[3].ToUpperInvariant() : "TRUE";
                    var rawDmg = (int)Math.Min(cap > 0 ? cap : int.MaxValue, target.MaxHp * pct / 1000L * Math.Max(1, buffLayer));
                    SettleDamage(caster, target, skillId, dmgType, 0, Math.Max(1, rawDmg), 0, 1000, 0, 0, 0, chainDepth, nowMillis, outHits);
                    return null;
                }

            case "DAMAGE_BY_TARGET_BUFF":
                {
                    var buffIds = tokens.Length > 0
                        ? tokens[0].Split('|', StringSplitOptions.RemoveEmptyEntries).Select(item => int.TryParse(item, out var parsed) ? parsed : 0).Where(id => id > 0).ToHashSet()
                        : new HashSet<int>();
                    var coefWith = tokens.Length > 1 && int.TryParse(tokens[1], out var cw) ? cw : 600;
                    var coefPerLayer = tokens.Length > 2 && int.TryParse(tokens[2], out var cpl) ? cpl : 500;
                    var consume = tokens.Length > 3 && tokens[3] == "1";
                    var dmgType = tokens.Length > 4 ? tokens[4].ToUpperInvariant() : "TRUE";
                    var coefWithout = tokens.Length > 5 && int.TryParse(tokens[5], out var cwo) ? cwo : 400;
                    var bonusCrit = tokens.Length > 6 && int.TryParse(tokens[6], out var bc) ? bc : 0;

                    var layers = target.Buffs.GetTotalLayers(buffIds);
                    var totalCoef = layers > 0 ? coefWith + layers * coefPerLayer : coefWithout;
                    if (consume && layers > 0)
                    {
                        var toRemove = target.Buffs.Buffs.Where(buff => buffIds.Contains(buff.Config.Id)).ToList();
                        foreach (var buff in toRemove)
                        {
                            RemoveBuffInstance(target, buff, BuffRemoveReason.Manual, nowMillis);
                        }
                    }
                    SettleDamage(caster, target, skillId, dmgType, totalCoef, 20, layers > 0 ? bonusCrit : 0, 0, 0, 0, 0, chainDepth, nowMillis, outHits);
                    return null;
                }

            case "HEAL_CALC":
                {
                    var coef = tokens.Length > 0 && int.TryParse(tokens[0], out var c) ? c : 1000;
                    var flat = tokens.Length > 1 && int.TryParse(tokens[1], out var f) ? f : 50;
                    var maxHpPct = tokens.Length > 2 && int.TryParse(tokens[2], out var mp) ? mp : 0;
                    var baseHeal = (long)(Math.Max(caster.Numerics.GetFinal(NumericType.MagicAttack), caster.Numerics.GetFinal(NumericType.Attack)) * coef / 1000L + flat + target.MaxHp * maxHpPct / 1000L);
                    var healInc = 1000L + caster.Numerics.GetFinal(NumericType.HealIncPct);
                    var healRecv = Math.Max(100L, 1000L + target.Numerics.GetFinal(NumericType.HealRecvPct));
                    var finalHeal = (int)Math.Max(1L, baseHeal * healInc / 1000L * healRecv / 1000L);
                    target.Hp = Math.Min(target.MaxHp, target.Hp + finalHeal);
                    BroadcastEntityStat(target);
                    outHits.Add(new SkillHitEntry { TargetEntityId = target.EntityId, Heal = finalHeal, RemainHp = target.Hp, RemainShield = target.Buffs.TotalShield });
                    return null;
                }

            case "MODIFY_MP":
                {
                    var flat = tokens.Length > 0 && int.TryParse(tokens[0], out var f) ? f : 20;
                    var maxMpPct = tokens.Length > 1 && int.TryParse(tokens[1], out var p) ? p : 0;
                    var delta = flat + (int)(target.MaxMp * maxMpPct / 1000L);
                    target.Mp = Math.Clamp(target.Mp + delta, 0, target.MaxMp);
                    BroadcastEntityStat(target);
                    return null;
                }

            case "ADD_SHIELD":
                {
                    var flat = tokens.Length > 0 && int.TryParse(tokens[0], out var f) ? f : 100;
                    var atkPct = tokens.Length > 1 && int.TryParse(tokens[1], out var ap) ? ap : 0;
                    var maxHpPct = tokens.Length > 2 && int.TryParse(tokens[2], out var hp) ? hp : 0;
                    var shieldAmount = (int)Math.Max(1L, flat + caster.Numerics.GetFinal(NumericType.Attack) * atkPct / 1000L + target.MaxHp * maxHpPct / 1000L);
                    var shieldEntry = new ShieldEntry
                    {
                        BuffInstanceId = buffInstanceId,
                        RemainingAmount = shieldAmount,
                        ExpireAtMillis = nowMillis + 10_000L
                    };
                    target.Buffs.Shields.Add(shieldEntry);
                    PushNumericSync(target, includeFullAttrs: false);
                    return () =>
                    {
                        target.Buffs.Shields.Remove(shieldEntry);
                        PushNumericSync(target, includeFullAttrs: false);
                    };
                }

            case "ADD_BUFF":
                if (tokens.Length >= 1 && int.TryParse(tokens[0], out var addBuffId))
                {
                    var layer = tokens.Length > 1 && int.TryParse(tokens[1], out var l) ? l : 1;
                    var durationOverride = tokens.Length > 2 && int.TryParse(tokens[2], out var d) ? d : 0;
                    var chance = tokens.Length > 3 && int.TryParse(tokens[3], out var ch) ? ch : 1000;
                    if (Random.Shared.Next(1000) < chance)
                    {
                        AddBuff(caster, target, addBuffId, layer, durationOverride, nowMillis);
                    }
                }
                return null;

            case "DISPEL_BUFF":
                {
                    var maxCount = tokens.Length > 1 && int.TryParse(tokens[1], out var mc) ? mc : 2;
                    var toDispel = target.Buffs.Buffs
                        .Where(buff => buff.Config.DispelPriority > 0 && (buff.Config.Category == 2 || buff.Config.Category == 3))
                        .Take(maxCount)
                        .ToList();
                    foreach (var buff in toDispel)
                    {
                        RemoveBuffInstance(target, buff, BuffRemoveReason.Dispel, nowMillis);
                    }
                    return null;
                }

            case "TELEPORT":
                {
                    var maxDist = tokens.Length > 0 && float.TryParse(tokens[0], out var md) ? md : 10f;
                    var dx = castPosX - caster.PosX;
                    var dz = castPosZ - caster.PosZ;
                    var dist = MathF.Sqrt(dx * dx + dz * dz);
                    var destX = dist > maxDist && dist > 0.01f ? caster.PosX + dx / dist * maxDist : castPosX;
                    var destZ = dist > maxDist && dist > 0.01f ? caster.PosZ + dz / dist * maxDist : castPosZ;
                    var (rx, ry, rz, _) = CollisionGrid.RaycastWalkable(caster.PosX, caster.PosZ, destX, destZ);
                    MoveEntityAndSyncAoi(caster, rx, ry, rz, caster.Yaw, moving: false, moveSource: 1);
                    return null;
                }

            case "DASH_CHARGE":
                if (skillTargetId > 0L && Entities.TryGetValue(skillTargetId, out var chargeTarget))
                {
                    var stopBefore = tokens.Length > 1 && float.TryParse(tokens[1], out var sb) ? sb : 1.8f;
                    var dx = chargeTarget.PosX - caster.PosX;
                    var dz = chargeTarget.PosZ - caster.PosZ;
                    var dist = MathF.Sqrt(dx * dx + dz * dz);
                    if (dist > stopBefore)
                    {
                        var ratio = (dist - stopBefore) / dist;
                        var destX = caster.PosX + dx * ratio;
                        var destZ = caster.PosZ + dz * ratio;
                        var (rx, ry, rz, _) = CollisionGrid.RaycastWalkable(caster.PosX, caster.PosZ, destX, destZ);
                        MoveEntityAndSyncAoi(caster, rx, ry, rz, MathF.Atan2(dx, dz), moving: false, moveSource: 1);
                    }
                }
                return null;

            case "KNOCKBACK":
                if (!target.Numerics.HasState(NumericType.StateSuperArmor) && !target.Numerics.HasState(NumericType.StateInvincible))
                {
                    var pushDist = tokens.Length > 0 && float.TryParse(tokens[0], out var pd) ? pd : 5f;
                    var wallStunBuffId = tokens.Length > 2 && int.TryParse(tokens[2], out var wb) ? wb : 0;
                    var dx = target.PosX - caster.PosX;
                    var dz = target.PosZ - caster.PosZ;
                    var dist = MathF.Max(0.1f, MathF.Sqrt(dx * dx + dz * dz));
                    var destX = target.PosX + (dx / dist) * pushDist;
                    var destZ = target.PosZ + (dz / dist) * pushDist;
                    var (rx, ry, rz, hitWall) = CollisionGrid.RaycastWalkable(target.PosX, target.PosZ, destX, destZ);
                    MoveEntityAndSyncAoi(target, rx, ry, rz, target.Yaw, moving: false, moveSource: 2);
                    if (hitWall && wallStunBuffId > 0)
                    {
                        AddBuff(caster, target, wallStunBuffId, 1, 0, nowMillis);
                    }
                }
                return null;

            case "PULL_GATHER":
                if (!target.Numerics.HasState(NumericType.StateSuperArmor) && !target.Numerics.HasState(NumericType.StateInvincible))
                {
                    var (rx, ry, rz, _) = CollisionGrid.RaycastWalkable(target.PosX, target.PosZ, castPosX, castPosZ);
                    MoveEntityAndSyncAoi(target, rx, ry, rz, target.Yaw, moving: false, moveSource: 2);
                }
                return null;

            case "SPAWN_DOT_ZONE":
                {
                    var follow = tokens.Length > 0 && tokens[0].Equals("FOLLOW", StringComparison.OrdinalIgnoreCase);
                    var radius = tokens.Length > 1 && float.TryParse(tokens[1], out var r) ? r : 5f;
                    var durationMs = tokens.Length > 2 && int.TryParse(tokens[2], out var d) ? d : 3000;
                    var intervalMs = tokens.Length > 3 && int.TryParse(tokens[3], out var iv) ? iv : 500;
                    var tickEffectIds = ParseIdList(tokens.Length > 4 ? tokens[4] : string.Empty);
                    var tickBuffIds = ParseIdList(tokens.Length > 5 ? tokens[5] : string.Empty);
                    var zone = new ActiveSceneZone
                    {
                        ZoneId = _idService.NextRuntimeEntityId(),
                        CasterEntityId = caster.EntityId,
                        SkillId = skillId,
                        IsTrap = false,
                        FollowCaster = follow,
                        PosX = follow ? caster.PosX : castPosX,
                        PosZ = follow ? caster.PosZ : castPosZ,
                        EffectRadius = radius,
                        IntervalMs = Math.Max(200, intervalMs),
                        NextTickAtMillis = nowMillis,
                        ExpireAtMillis = nowMillis + durationMs,
                        EffectIds = tickEffectIds,
                        BuffIds = tickBuffIds
                    };
                    ActiveZones.Add(zone);
                    BroadcastToNearbyPlayers(caster, new MapSkillEffectPush
                    {
                        CasterEntityId = caster.EntityId,
                        SkillId = skillId,
                        EffectKind = "zone",
                        EndPos = new Vector3Proto { X = zone.PosX, Y = 0f, Z = zone.PosZ },
                        Radius = radius,
                        DurationMs = durationMs
                    }, includeSelf: true);
                    return null;
                }

            case "SPAWN_TRAP":
                {
                    var triggerRadius = tokens.Length > 0 && float.TryParse(tokens[0], out var tr) ? tr : 2.5f;
                    var effectRadius = tokens.Length > 1 && float.TryParse(tokens[1], out var er) ? er : 5f;
                    var armDelayMs = tokens.Length > 2 && int.TryParse(tokens[2], out var ad) ? ad : 500;
                    var durationMs = tokens.Length > 3 && int.TryParse(tokens[3], out var dm) ? dm : 15000;
                    var maxTraps = tokens.Length > 4 && int.TryParse(tokens[4], out var mt) ? mt : 3;
                    var trapEffects = ParseIdList(tokens.Length > 5 ? tokens[5] : string.Empty);
                    var trapBuffs = ParseIdList(tokens.Length > 6 ? tokens[6] : string.Empty);

                    var existingTraps = ActiveZones.Where(zone => zone.IsTrap && zone.CasterEntityId == caster.EntityId).ToList();
                    while (existingTraps.Count >= maxTraps)
                    {
                        ActiveZones.Remove(existingTraps[0]);
                        existingTraps.RemoveAt(0);
                    }
                    var trap = new ActiveSceneZone
                    {
                        ZoneId = _idService.NextRuntimeEntityId(),
                        CasterEntityId = caster.EntityId,
                        SkillId = skillId,
                        IsTrap = true,
                        PosX = castPosX,
                        PosZ = castPosZ,
                        TriggerRadius = triggerRadius,
                        EffectRadius = effectRadius,
                        ArmedAtMillis = nowMillis + armDelayMs,
                        ExpireAtMillis = nowMillis + durationMs,
                        EffectIds = trapEffects,
                        BuffIds = trapBuffs
                    };
                    ActiveZones.Add(trap);
                    BroadcastToNearbyPlayers(caster, new MapSkillEffectPush
                    {
                        CasterEntityId = caster.EntityId,
                        SkillId = skillId,
                        EffectKind = "trap",
                        EndPos = new Vector3Proto { X = trap.PosX, Y = 0f, Z = trap.PosZ },
                        Radius = effectRadius,
                        DurationMs = durationMs
                    }, includeSelf: true);
                    return null;
                }

            case "CHAIN_BOUNCE":
                {
                    var maxBounces = tokens.Length > 0 && int.TryParse(tokens[0], out var mb) ? mb : 4;
                    var bounceRadius = tokens.Length > 1 && float.TryParse(tokens[1], out var br) ? br : 10f;
                    var bounceEffectId = tokens.Length > 3 && int.TryParse(tokens[3], out var be) ? be : 401;
                    var visited = new HashSet<long> { target.EntityId };
                    var current = target;
                    var chainPush = new MapSkillEffectPush
                    {
                        CasterEntityId = caster.EntityId,
                        SkillId = skillId,
                        EffectKind = "chain"
                    };
                    chainPush.ChainTargets.Add(current.EntityId);
                    ExecuteEffectById(caster, current, skillId, bounceEffectId, current.EntityId, current.PosX, current.PosZ, 1, 0L, chainDepth, nowMillis, outHits);

                    for (var bounceIndex = 1; bounceIndex < maxBounces; bounceIndex++)
                    {
                        var nextTarget = Entities.Values
                            .Where(entity => !visited.Contains(entity.EntityId) && IsValidFactionTarget(caster, entity, 1))
                            .Where(entity => HorizontalDistance(current.PosX, current.PosZ, entity.PosX, entity.PosZ) <= bounceRadius)
                            .OrderBy(entity => HorizontalDistance(current.PosX, current.PosZ, entity.PosX, entity.PosZ))
                            .FirstOrDefault();
                        if (nextTarget is null)
                        {
                            break;
                        }
                        visited.Add(nextTarget.EntityId);
                        current = nextTarget;
                        chainPush.ChainTargets.Add(current.EntityId);
                        ExecuteEffectById(caster, current, skillId, bounceEffectId, current.EntityId, current.PosX, current.PosZ, 1, 0L, chainDepth, nowMillis, outHits);
                    }
                    BroadcastToNearbyPlayers(caster, chainPush, includeSelf: true);
                    return null;
                }

            case "SUMMON_UNIT":
                {
                    var summonCfgId = tokens.Length > 0 && int.TryParse(tokens[0], out var sc) ? sc : 1002;
                    var durationMs = tokens.Length > 1 && int.TryParse(tokens[1], out var dm) ? dm : 30000;
                    var inheritAtkPct = tokens.Length > 3 && int.TryParse(tokens[3], out var ia) ? ia : 700;
                    var inheritHpPct = tokens.Length > 4 && int.TryParse(tokens[4], out var ih) ? ih : 800;
                    SpawnSummonEntity(caster, summonCfgId, durationMs, inheritAtkPct, inheritHpPct, nowMillis);
                    return null;
                }

            case "REDUCE_COOLDOWN":
                if (tokens.Length >= 1 && int.TryParse(tokens[0], out var cdSkillId))
                {
                    caster.SkillCooldowns.Remove(cdSkillId);
                }
                return null;

            case "TAUNT":
                {
                    var radius = tokens.Length > 0 && float.TryParse(tokens[0], out var r) ? r : 8f;
                    foreach (var entity in Entities.Values)
                    {
                        if (entity.EntityType == MapEntityType.EntityMonster && !entity.IsDead && !entity.IsDummy
                            && HorizontalDistance(caster.PosX, caster.PosZ, entity.PosX, entity.PosZ) <= radius)
                        {
                            entity.TauntTargetEntityId = caster.EntityId;
                            entity.ThreatTable[caster.EntityId] = (entity.ThreatTable.Values.DefaultIfEmpty(0L).Max()) + 1000L;
                        }
                    }
                    return null;
                }

            case "AURA_PULSE":
                if (tokens.Length >= 3 && float.TryParse(tokens[0], out var auraRadius) && int.TryParse(tokens[2], out var auraBuffId))
                {
                    var allyMode = tokens[1].Equals("ALLY", StringComparison.OrdinalIgnoreCase);
                    foreach (var entity in Entities.Values)
                    {
                        if (entity.IsDead || HorizontalDistance(target.PosX, target.PosZ, entity.PosX, entity.PosZ) > auraRadius)
                        {
                            continue;
                        }
                        if (IsValidFactionTarget(target, entity, allyMode ? 2 : 1))
                        {
                            AddBuff(target, entity, auraBuffId, 1, 0, nowMillis);
                        }
                    }
                }
                return null;

            case "THREAT_MODIFY":
                if (target.EntityType == MapEntityType.EntityMonster && tokens.Length >= 1 && long.TryParse(tokens[0], out var threatDelta))
                {
                    target.ThreatTable.TryGetValue(caster.EntityId, out var existingThreat);
                    target.ThreatTable[caster.EntityId] = Math.Max(0L, existingThreat + threatDelta);
                }
                return null;

            case "REGISTER_TRIGGER":
                if (tokens.Length >= 5)
                {
                    var triggerEntry = new CombatTriggerEntry
                    {
                        BuffInstanceId = buffInstanceId,
                        EventType = tokens[0].ToUpperInvariant(),
                        ChancePct = int.TryParse(tokens[1], out var ch) ? ch : 1000,
                        InternalCdMs = int.TryParse(tokens[2], out var cd) ? cd : 0,
                        SkillIdFilter = int.TryParse(tokens[3], out var sf) ? sf : 0,
                        TriggerEffectIds = ParseIdList(tokens[4])
                    };
                    target.Buffs.Triggers.Add(triggerEntry);
                    return () =>
                    {
                        target.Buffs.Triggers.Remove(triggerEntry);
                    };
                }
                return null;

            default:
                return null;
        }
    }

    // ==================== 统一伤害、护盾、背击、吸血、反伤与死亡结算 ====================

    private void SettleDamage(
        MapEntity attacker,
        MapEntity defender,
        int skillId,
        string damageType,
        int coef,
        int flat,
        int bonusCrit,
        int ignoreArmorPct,
        int extraLifestealPct,
        int executePerLost,
        int executeCritBelowPct,
        int chainDepth,
        long nowMillis,
        List<SkillHitEntry> outHits)
    {
        if (defender.IsDead)
        {
            return;
        }

        // 无敌或动作翻滚无敌帧拦截
        if (defender.Numerics.HasState(NumericType.StateInvincible) || defender.Numerics.HasState(NumericType.StateDodgeIframe))
        {
            outHits.Add(new SkillHitEntry { TargetEntityId = defender.EntityId, Immune = true, RemainHp = defender.Hp, RemainShield = defender.Buffs.TotalShield });
            return;
        }

        // 命中与闪避判定（真伤/眩晕不可闪避）
        if (damageType != "TRUE" && !defender.Numerics.HasState(NumericType.StateStun))
        {
            var hitRate = attacker.Numerics.GetFinal(NumericType.HitRate);
            var dodgeRate = Math.Min(600L, defender.Numerics.GetFinal(NumericType.DodgeRate));
            var hitChance = Math.Clamp((int)(hitRate - dodgeRate), 150, 1000);
            if (Random.Shared.Next(1000) >= hitChance)
            {
                outHits.Add(new SkillHitEntry { TargetEntityId = defender.EntityId, Dodge = true, RemainHp = defender.Hp, RemainShield = defender.Buffs.TotalShield });
                return;
            }
        }

        var atkValue = damageType == "MAGIC"
            ? Math.Max(1L, attacker.Numerics.GetFinal(NumericType.MagicAttack))
            : Math.Max(1L, attacker.Numerics.GetFinal(NumericType.Attack));
        var baseDamage = atkValue * coef / 1000.0 + flat;

        // 护甲与穿透
        if (damageType != "TRUE")
        {
            var rawArmor = damageType == "MAGIC"
                ? defender.Numerics.GetFinal(NumericType.ArmorM)
                : defender.Numerics.GetFinal(NumericType.ArmorP);
            var totalPen = Math.Clamp(ignoreArmorPct + attacker.Numerics.GetFinal(NumericType.ArmorPenPct), 0L, 900L);
            var effArmor = Math.Max(0.0, rawArmor * (1000.0 - totalPen) / 1000.0);
            var armorFactor = Math.Max(0.15, 1.0 - effArmor / (effArmor + 100.0));
            baseDamage *= armorFactor;
        }

        // 增减伤、斩杀、背击（TeraSrc 特色）与 ±6% 浮动
        var incRedFactor = Math.Max(0.2, (1000.0 + attacker.Numerics.GetFinal(NumericType.DmgIncPct) - defender.Numerics.GetFinal(NumericType.DmgRedPct)) / 1000.0);
        baseDamage *= incRedFactor;

        var lostHpPct = (int)((1.0 - (double)defender.Hp / Math.Max(1, defender.MaxHp)) * 100.0);
        if (executePerLost > 0 && lostHpPct > 0)
        {
            baseDamage *= 1.0 + lostHpPct * executePerLost / 1000.0;
        }

        var isBackAttack = IsBackAttack(attacker, defender);
        if (isBackAttack)
        {
            baseDamage *= 1.0 + (150L + attacker.Numerics.GetFinal(NumericType.BackAtkBonusPct)) / 1000.0;
        }

        var variance = 0.94 + Random.Shared.NextDouble() * 0.12;
        baseDamage *= variance;

        // 暴击判定
        var defenderHpPct = (int)((double)defender.Hp / Math.Max(1, defender.MaxHp) * 100.0);
        var critRate = Math.Clamp((int)(attacker.Numerics.GetFinal(NumericType.CritRate) + bonusCrit), 0, 1000);
        var isCrit = (executeCritBelowPct > 0 && defenderHpPct <= executeCritBelowPct) || Random.Shared.Next(1000) < critRate;
        if (isCrit)
        {
            var critBonus = Math.Max(500L, attacker.Numerics.GetFinal(NumericType.CritDamage));
            baseDamage *= (1000.0 + critBonus) / 1000.0;
        }

        var finalDamage = Math.Max(1, (int)Math.Round(baseDamage));

        // 护盾队列吸收
        var absorbed = 0;
        if (defender.Buffs.Shields.Count > 0)
        {
            var remaining = finalDamage;
            var brokenBuffIds = new List<long>();
            foreach (var shield in defender.Buffs.Shields.OrderBy(item => item.ExpireAtMillis).ToList())
            {
                if (remaining <= 0)
                {
                    break;
                }
                var take = Math.Min(shield.RemainingAmount, remaining);
                shield.RemainingAmount -= take;
                absorbed += take;
                remaining -= take;
                if (shield.RemainingAmount <= 0)
                {
                    defender.Buffs.Shields.Remove(shield);
                    if (shield.BuffInstanceId > 0L)
                    {
                        brokenBuffIds.Add(shield.BuffInstanceId);
                    }
                }
            }
            finalDamage = remaining;
            foreach (var brokenId in brokenBuffIds)
            {
                var brokenBuff = defender.Buffs.Buffs.FirstOrDefault(buff => buff.InstanceId == brokenId);
                if (brokenBuff is not null)
                {
                    RemoveBuffInstance(defender, brokenBuff, BuffRemoveReason.Manual, nowMillis);
                }
            }
        }

        // 致死拦截事件（如战士「不屈意志」保留 1 血并生成护盾）
        if (finalDamage >= defender.Hp && defender.Hp > 0 && !defender.IsDummy)
        {
            if (FireCombatTriggers(defender, "ON_BEFORE_FATAL", skillId, chainDepth, nowMillis, outHits))
            {
                finalDamage = Math.Max(0, defender.Hp - 1);
            }
        }

        if (!defender.IsDummy)
        {
            defender.Hp = Math.Max(0, defender.Hp - finalDamage);
        }

        // 吸血回复
        var totalLifesteal = attacker.Numerics.GetFinal(NumericType.LifestealPct) + extraLifestealPct;
        if (totalLifesteal > 0L && finalDamage > 0 && !attacker.IsDead)
        {
            var leechHp = (int)Math.Max(1L, finalDamage * totalLifesteal / 1000L);
            attacker.Hp = Math.Min(attacker.MaxHp, attacker.Hp + leechHp);
        }

        // 怪物仇恨与世界 Boss 伤害榜
        if (defender.EntityType == MapEntityType.EntityMonster)
        {
            var threatOwnerId = attacker.EntityType == MapEntityType.EntitySummon ? attacker.OwnerEntityId : attacker.EntityId;
            defender.ThreatTable.TryGetValue(threatOwnerId, out var prevThreat);
            defender.ThreatTable[threatOwnerId] = prevThreat + finalDamage;
            if (defender.IsBoss)
            {
                defender.BossDamageStats.TryGetValue(threatOwnerId, out var prevBossDmg);
                defender.BossDamageStats[threatOwnerId] = prevBossDmg + finalDamage;
            }
        }

        // 暴击事件钩子
        if (isCrit && chainDepth < MaxChainDepth)
        {
            FireCombatTriggers(attacker, "ON_CRIT", skillId, chainDepth + 1, nowMillis, outHits);
        }

        // 反伤（带递归深度上限，彻底防双反甲死循环）
        var reflectPct = defender.Numerics.GetFinal(NumericType.ReflectPct);
        if (reflectPct > 0L && finalDamage > 0 && chainDepth < MaxChainDepth && !attacker.IsDead)
        {
            var reflectDmg = Math.Max(1, (int)(finalDamage * reflectPct / 1000L));
            SettleDamage(defender, attacker, skillId, "TRUE", 0, reflectDmg, 0, 1000, 0, 0, 0, chainDepth + 1, nowMillis, outHits);
        }

        var killed = !defender.IsDummy && defender.Hp <= 0;
        outHits.Add(new SkillHitEntry
        {
            TargetEntityId = defender.EntityId,
            Damage = finalDamage,
            ShieldAbsorbed = absorbed,
            Crit = isCrit,
            BackAttack = isBackAttack,
            Killed = killed,
            RemainHp = defender.Hp,
            RemainShield = defender.Buffs.TotalShield
        });

        BroadcastEntityStat(defender);
        if (killed)
        {
            HandleEntityKilled(attacker, defender, nowMillis);
        }
    }

    private void HandleEntityKilled(MapEntity killer, MapEntity victim, long nowMillis)
    {
        victim.IsDead = true;
        CancelPendingCasts(victim);

        // 死亡移除所有 DeathRemove==true 的战斗 Buff
        var deathRemovals = victim.Buffs.Buffs.Where(buff => buff.Config.DeathRemove).ToList();
        foreach (var buff in deathRemovals)
        {
            RemoveBuffInstance(victim, buff, BuffRemoveReason.Death, nowMillis);
        }

        var killerRoleId = killer.EntityType == MapEntityType.EntitySummon ? killer.OwnerEntityId : killer.EntityId;

        if (victim.EntityType == MapEntityType.EntityMonster)
        {
            var monsterConfig = _tables.TbMonsterConfig.GetOrDefault(victim.ConfigId);
            victim.ThreatTable.Clear();
            if (DungeonType == 0 && monsterConfig is not null && monsterConfig.RespawnSec > 0)
            {
                victim.RespawnAtMillis = nowMillis + monsterConfig.RespawnSec * 1000L;
            }

            // 通知击杀玩家获得经验、金币与任务进度
            if (Entities.TryGetValue(killerRoleId, out var killerPlayer) && killerPlayer.EntityType == MapEntityType.EntityPlayer && monsterConfig is not null)
            {
                _onKillMonsterReward(killerRoleId, new PlayerKillMonsterRewardAsk
                {
                    MonsterId = monsterConfig.Id,
                    ExpReward = monsterConfig.ExpReward,
                    GoldReward = monsterConfig.GoldReward
                });

                // 概率生成地面掉落物
                if (monsterConfig.DropItemId > 0 && Random.Shared.Next(1000) < monsterConfig.DropRatePct)
                {
                    SpawnDropItem(monsterConfig.DropItemId, 1, victim.PosX, victim.PosZ, killerRoleId, nowMillis);
                }

                // 世界 Boss 击杀上报 Center 广播跑马灯
                if (victim.IsBoss && (monsterConfig.Id == 2001 || monsterConfig.Id == 2002))
                {
                    var bossDungeonId = monsterConfig.Id == 2001 ? 6 : 7;
                    var reportSector = monsterConfig.Id == 2002 ? 0 : killerPlayer.SectorId;
                    _reportWorldBossKilled(bossDungeonId, reportSector, killerPlayer.Name);
                }
            }

            // 怪物死亡后立即从九宫格 AOI 移出并向视野内玩家广播离开，避免尸体留在原地
            var leaveNeighbors = AoiManager.RemoveEntity(victim.EntityId);
            if (leaveNeighbors.Count > 0)
            {
                var leavePush = new MapEntityLeavePush();
                leavePush.EntityIds.Add(victim.EntityId);
                foreach (var neighborId in leaveNeighbors)
                {
                    if (Entities.TryGetValue(neighborId, out var neighbor) && neighbor.EntityType == MapEntityType.EntityPlayer)
                    {
                        _pushToPlayer(neighbor.EntityId, leavePush);
                    }
                }
            }

            // 不再刷新的副本/召唤/GM 怪物直接从实体表清理；野外常驻怪保留至 RespawnAtMillis 到点后重刷进 AOI
            if (victim.RespawnAtMillis <= 0L)
            {
                Entities.Remove(victim.EntityId);
            }

            // 副本/爬塔清怪进度推进与终局结算
            if (DungeonType > 0)
            {
                _killedMonsters++;
                CheckDungeonClear(nowMillis);
            }
        }
        else if (victim.EntityType == MapEntityType.EntityPlayer)
        {
            _pushToPlayer(victim.EntityId, new MapPlayerDeadPush
            {
                KillerEntityId = killer.EntityId,
                KillerName = killer.Name,
                RespawnCostDiamond = _tables.TbGlobalConfig.Data.RespawnCostDiamond
            });

            // 1v1 / 3v3 竞技场淘汰结算
            if (DungeonType == 4 || DungeonType == 5)
            {
                SettleArenaMatch(winnerRoleId: killerRoleId, loserRoleId: victim.EntityId);
            }
        }
    }

    // ==================== Buff 生命周期与 Tick ====================

    private void AddBuff(MapEntity caster, MapEntity target, int buffConfigId, int addLayer, int durationOverrideMs, long nowMillis)
    {
        var buffConfig = _tables.TbBuffConfig.GetOrDefault(buffConfigId);
        if (buffConfig is null || target.IsDead)
        {
            return;
        }

        // 无敌/霸体免疫校验
        if (caster.EntityId != target.EntityId)
        {
            if (target.Numerics.HasState(NumericType.StateInvincible) && (buffConfig.Category == 2 || buffConfig.Category == 3))
            {
                return;
            }
            if (target.Numerics.HasState(NumericType.StateSuperArmor) && buffConfig.Category == 3)
            {
                return;
            }
        }
        if (buffConfig.MutexBuffIds.Any(mutexId => target.Buffs.HasBuff(mutexId)))
        {
            return;
        }

        // 覆盖旧 Buff
        foreach (var overlayId in buffConfig.OverlayBuffIds)
        {
            var oldBuffs = target.Buffs.Buffs.Where(item => item.Config.Id == overlayId).ToList();
            foreach (var oldBuff in oldBuffs)
            {
                RemoveBuffInstance(target, oldBuff, BuffRemoveReason.Overlay, nowMillis);
            }
        }

        var durationMs = durationOverrideMs > 0 ? durationOverrideMs : buffConfig.DurationMs;
        var expireAt = durationMs > 0 ? nowMillis + durationMs : 0L;
        var existing = target.Buffs.Buffs.FirstOrDefault(item => item.Config.Id == buffConfigId);

        if (existing is not null && buffConfig.Coexist != 0)
        {
            if (buffConfig.Coexist == 4)
            {
                return;
            }
            if (buffConfig.Coexist == 3)
            {
                RemoveBuffInstance(target, existing, BuffRemoveReason.Overlay, nowMillis);
            }
            else if (buffConfig.Coexist == 2)
            {
                existing.ExpireAtMillis = expireAt;
                BroadcastBuffChange(target, added: existing, removedId: 0L);
                return;
            }
            else if (buffConfig.Coexist == 1)
            {
                foreach (var revert in existing.RevertCallbacks)
                {
                    revert();
                }
                existing.RevertCallbacks.Clear();
                existing.Layer = Math.Min(Math.Max(1, buffConfig.MaxLayer), existing.Layer + Math.Max(1, addLayer));
                existing.ExpireAtMillis = expireAt;
                ApplyBuffAddEffects(caster, target, existing, nowMillis);
                BroadcastBuffChange(target, added: existing, removedId: 0L);

                if (existing.Layer >= buffConfig.MaxLayer && buffConfig.MaxLayerEffects.Count > 0)
                {
                    var triggerHits = new List<SkillHitEntry>();
                    foreach (var maxEffId in buffConfig.MaxLayerEffects)
                    {
                        ExecuteEffectById(caster, target, 0, maxEffId, target.EntityId, target.PosX, target.PosZ, existing.Layer, existing.InstanceId, 0, nowMillis, triggerHits);
                    }
                    if (buffConfig.ResetLayerOnMax)
                    {
                        RemoveBuffInstance(target, existing, BuffRemoveReason.MaxLayer, nowMillis);
                    }
                }
                return;
            }
        }

        var newBuff = new BuffInstance
        {
            InstanceId = _idService.NextBuffInstanceId(),
            Config = buffConfig,
            CasterEntityId = caster.EntityId,
            Layer = Math.Clamp(addLayer, 1, Math.Max(1, buffConfig.MaxLayer)),
            ExpireAtMillis = expireAt,
            NextTickAtMillis = buffConfig.TickIntervalMs > 0 ? nowMillis + buffConfig.TickIntervalMs : 0L
        };
        target.Buffs.Buffs.Add(newBuff);
        ApplyBuffAddEffects(caster, target, newBuff, nowMillis);
        BroadcastBuffChange(target, added: newBuff, removedId: 0L);
    }

    private void ApplyBuffAddEffects(MapEntity caster, MapEntity target, BuffInstance buffInstance, long nowMillis)
    {
        var tempHits = new List<SkillHitEntry>();
        foreach (var addEffectId in buffInstance.Config.AddEffects)
        {
            var revert = ExecuteEffectById(caster, target, 0, addEffectId, target.EntityId, target.PosX, target.PosZ, buffInstance.Layer, buffInstance.InstanceId, 0, nowMillis, tempHits);
            if (revert is not null)
            {
                buffInstance.RevertCallbacks.Add(revert);
            }
        }
    }

    private void RemoveBuffInstance(MapEntity target, BuffInstance buffInstance, BuffRemoveReason reason, long nowMillis)
    {
        if (!target.Buffs.Buffs.Remove(buffInstance))
        {
            return;
        }
        foreach (var revert in buffInstance.RevertCallbacks)
        {
            revert();
        }
        buffInstance.RevertCallbacks.Clear();

        var caster = Entities.TryGetValue(buffInstance.CasterEntityId, out var foundCaster) ? foundCaster : target;
        var tempHits = new List<SkillHitEntry>();
        foreach (var removeEffId in buffInstance.Config.RemoveEffects)
        {
            ExecuteEffectById(caster, target, 0, removeEffId, target.EntityId, target.PosX, target.PosZ, buffInstance.Layer, buffInstance.InstanceId, 0, nowMillis, tempHits);
        }

        // ExpireEffects 仅在自然到期(Timeout)触发，驱散(Dispel)不引爆！
        if (reason == BuffRemoveReason.Timeout && buffInstance.Config.ExpireEffects.Count > 0)
        {
            foreach (var expireEffId in buffInstance.Config.ExpireEffects)
            {
                ExecuteEffectById(caster, target, 0, expireEffId, target.EntityId, target.PosX, target.PosZ, buffInstance.Layer, buffInstance.InstanceId, 0, nowMillis, tempHits);
            }
            if (tempHits.Count > 0)
            {
                var explodePush = new MapSkillEffectPush
                {
                    CasterEntityId = caster.EntityId,
                    SkillId = buffInstance.Config.Id,
                    EffectKind = "buff_expire_explode",
                    EndPos = new Vector3Proto { X = target.PosX, Y = target.PosY, Z = target.PosZ }
                };
                explodePush.Hits.AddRange(tempHits);
                BroadcastToNearbyPlayers(target, explodePush, includeSelf: true);
            }
        }

        BroadcastBuffChange(target, added: null, removedId: buffInstance.InstanceId);
    }

    private void TickEntityBuffs(MapEntity entity, long nowMillis)
    {
        if (entity.Buffs.Buffs.Count == 0)
        {
            return;
        }
        var buffSnapshot = entity.Buffs.Buffs.ToList();
        foreach (var buff in buffSnapshot)
        {
            if (buff.Config.TickIntervalMs > 0 && buff.NextTickAtMillis > 0L && nowMillis >= buff.NextTickAtMillis)
            {
                buff.NextTickAtMillis = nowMillis + buff.Config.TickIntervalMs;
                var caster = Entities.TryGetValue(buff.CasterEntityId, out var foundCaster) ? foundCaster : entity;
                var tickHits = new List<SkillHitEntry>();
                foreach (var tickEffId in buff.Config.TickEffects)
                {
                    ExecuteEffectById(caster, entity, 0, tickEffId, entity.EntityId, entity.PosX, entity.PosZ, buff.Layer, buff.InstanceId, 0, nowMillis, tickHits);
                }
                if (tickHits.Count > 0)
                {
                    var buffTickPush = new MapSkillEffectPush
                    {
                        CasterEntityId = caster.EntityId,
                        SkillId = buff.Config.Id,
                        EffectKind = "buff_tick",
                        EndPos = new Vector3Proto { X = entity.PosX, Y = entity.PosY, Z = entity.PosZ }
                    };
                    buffTickPush.Hits.AddRange(tickHits);
                    BroadcastToNearbyPlayers(entity, buffTickPush, includeSelf: true);
                }
            }

            if (buff.ExpireAtMillis > 0L && nowMillis >= buff.ExpireAtMillis)
            {
                RemoveBuffInstance(entity, buff, BuffRemoveReason.Timeout, nowMillis);
            }
        }
    }

    private bool FireCombatTriggers(MapEntity holder, string eventType, int skillId, int chainDepth, long nowMillis, List<SkillHitEntry> outHits)
    {
        var triggered = false;
        foreach (var trigger in holder.Buffs.Triggers.ToList())
        {
            if (trigger.EventType != eventType || nowMillis < trigger.NextReadyAtMillis)
            {
                continue;
            }
            if (trigger.SkillIdFilter > 0 && trigger.SkillIdFilter != skillId)
            {
                continue;
            }
            if (Random.Shared.Next(1000) >= trigger.ChancePct)
            {
                continue;
            }
            trigger.NextReadyAtMillis = nowMillis + trigger.InternalCdMs;
            foreach (var effId in trigger.TriggerEffectIds)
            {
                ExecuteEffectById(holder, holder, skillId, effId, holder.EntityId, holder.PosX, holder.PosZ, 1, trigger.BuffInstanceId, chainDepth, nowMillis, outHits);
            }
            triggered = true;
        }
        return triggered;
    }

    // ==================== 区域、陷阱、怪物/召唤物 AI 与副本结算 ====================

    private void TickActiveZones(long nowMillis)
    {
        for (var zoneIndex = ActiveZones.Count - 1; zoneIndex >= 0; zoneIndex--)
        {
            var zone = ActiveZones[zoneIndex];
            if (nowMillis >= zone.ExpireAtMillis || !Entities.TryGetValue(zone.CasterEntityId, out var caster) || caster.IsDead)
            {
                ActiveZones.RemoveAt(zoneIndex);
                continue;
            }

            if (zone.FollowCaster)
            {
                zone.PosX = caster.PosX;
                zone.PosZ = caster.PosZ;
            }

            if (zone.IsTrap)
            {
                if (nowMillis < zone.ArmedAtMillis)
                {
                    continue;
                }
                var triggeredBy = Entities.Values.FirstOrDefault(entity =>
                    IsValidFactionTarget(caster, entity, 1)
                    && HorizontalDistance(zone.PosX, zone.PosZ, entity.PosX, entity.PosZ) <= zone.TriggerRadius);
                if (triggeredBy is not null)
                {
                    var trapHits = new List<SkillHitEntry>();
                    foreach (var victim in Entities.Values.Where(entity =>
                        IsValidFactionTarget(caster, entity, 1)
                        && HorizontalDistance(zone.PosX, zone.PosZ, entity.PosX, entity.PosZ) <= zone.EffectRadius).ToList())
                    {
                        foreach (var effId in zone.EffectIds)
                        {
                            ExecuteEffectById(caster, victim, zone.SkillId, effId, victim.EntityId, zone.PosX, zone.PosZ, 1, 0L, 0, nowMillis, trapHits);
                        }
                        foreach (var buffId in zone.BuffIds)
                        {
                            AddBuff(caster, victim, buffId, 1, 0, nowMillis);
                        }
                    }
                    if (trapHits.Count > 0)
                    {
                        var trapTriggerPush = new MapSkillEffectPush
                        {
                            CasterEntityId = caster.EntityId,
                            SkillId = zone.SkillId,
                            EffectKind = "trap_trigger",
                            EndPos = new Vector3Proto { X = zone.PosX, Y = 0f, Z = zone.PosZ },
                            Radius = zone.EffectRadius
                        };
                        trapTriggerPush.Hits.AddRange(trapHits);
                        BroadcastToNearbyPlayers(caster, trapTriggerPush, includeSelf: true);
                    }
                    ActiveZones.RemoveAt(zoneIndex);
                }
            }
            else if (nowMillis >= zone.NextTickAtMillis)
            {
                zone.NextTickAtMillis = nowMillis + zone.IntervalMs;
                var zoneHits = new List<SkillHitEntry>();
                foreach (var victim in Entities.Values.Where(entity =>
                    IsValidFactionTarget(caster, entity, zone.TargetAlly ? 2 : 1)
                    && HorizontalDistance(zone.PosX, zone.PosZ, entity.PosX, entity.PosZ) <= zone.EffectRadius).ToList())
                {
                    foreach (var effId in zone.EffectIds)
                    {
                        ExecuteEffectById(caster, victim, zone.SkillId, effId, victim.EntityId, zone.PosX, zone.PosZ, 1, 0L, 0, nowMillis, zoneHits);
                    }
                    foreach (var buffId in zone.BuffIds)
                    {
                        AddBuff(caster, victim, buffId, 1, 0, nowMillis);
                    }
                }
                if (zoneHits.Count > 0)
                {
                    var zoneTickPush = new MapSkillEffectPush
                    {
                        CasterEntityId = caster.EntityId,
                        SkillId = zone.SkillId,
                        EffectKind = "zone_tick",
                        EndPos = new Vector3Proto { X = zone.PosX, Y = 0f, Z = zone.PosZ },
                        Radius = zone.EffectRadius
                    };
                    zoneTickPush.Hits.AddRange(zoneHits);
                    BroadcastToNearbyPlayers(caster, zoneTickPush, includeSelf: true);
                }
            }
        }
    }

    private void TickAiEntity(MapEntity aiEntity, long nowMillis)
    {
        if (aiEntity.Numerics.HasState(NumericType.StateStun))
        {
            return;
        }

        // 召唤物跟随主人并协同集火
        if (aiEntity.EntityType == MapEntityType.EntitySummon)
        {
            if (!Entities.TryGetValue(aiEntity.OwnerEntityId, out var owner) || owner.IsDead)
            {
                return;
            }
            var distToOwner = HorizontalDistance(aiEntity.PosX, aiEntity.PosZ, owner.PosX, owner.PosZ);
            if (distToOwner > 16f)
            {
                MoveEntityAndSyncAoi(aiEntity, owner.PosX + 1.5f, owner.PosY, owner.PosZ + 1.5f, owner.Yaw, moving: false, moveSource: 1);
                return;
            }
            var enemy = Entities.Values
                .Where(entity => entity.EntityType == MapEntityType.EntityMonster && !entity.IsDead && !entity.IsDummy)
                .OrderBy(entity => HorizontalDistance(aiEntity.PosX, aiEntity.PosZ, entity.PosX, entity.PosZ))
                .FirstOrDefault();
            if (enemy is not null && HorizontalDistance(aiEntity.PosX, aiEntity.PosZ, enemy.PosX, enemy.PosZ) <= 10f)
            {
                StepChaseOrAttack(aiEntity, enemy, 9001, 4.5f, nowMillis);
            }
            else if (distToOwner > 3.5f)
            {
                StepTowards(aiEntity, owner.PosX, owner.PosZ, 0.25f);
            }
            return;
        }

        var monsterConfig = _tables.TbMonsterConfig.GetOrDefault(aiEntity.ConfigId);
        if (monsterConfig is null)
        {
            return;
        }

        // 超出拉脱半径回归出生点回满血
        if (HorizontalDistance(aiEntity.PosX, aiEntity.PosZ, aiEntity.SpawnX, aiEntity.SpawnZ) > monsterConfig.LeashRadius)
        {
            aiEntity.ThreatTable.Clear();
            aiEntity.TauntTargetEntityId = 0L;
            aiEntity.Hp = aiEntity.MaxHp;
            MoveEntityAndSyncAoi(aiEntity, aiEntity.SpawnX, 0f, aiEntity.SpawnZ, 0f, moving: false, moveSource: 0);
            BroadcastEntityStat(aiEntity);
            return;
        }

        // 选择仇恨最高目标或警戒半径内最近玩家
        MapEntity? target = null;
        if (aiEntity.TauntTargetEntityId > 0L && Entities.TryGetValue(aiEntity.TauntTargetEntityId, out var tauntTarget) && !tauntTarget.IsDead)
        {
            target = tauntTarget;
        }
        else if (aiEntity.ThreatTable.Count > 0)
        {
            var topThreatId = aiEntity.ThreatTable.OrderByDescending(pair => pair.Value).First().Key;
            if (Entities.TryGetValue(topThreatId, out var topEntity) && !topEntity.IsDead)
            {
                target = topEntity;
            }
            else
            {
                aiEntity.ThreatTable.Remove(topThreatId);
            }
        }
        else
        {
            target = Entities.Values
                .Where(entity => entity.EntityType == MapEntityType.EntityPlayer && !entity.IsDead && !entity.Numerics.HasState(NumericType.StateStealth))
                .Where(entity => HorizontalDistance(aiEntity.PosX, aiEntity.PosZ, entity.PosX, entity.PosZ) <= monsterConfig.AggroRadius)
                .OrderBy(entity => HorizontalDistance(aiEntity.PosX, aiEntity.PosZ, entity.PosX, entity.PosZ))
                .FirstOrDefault();
        }

        if (target is null)
        {
            return;
        }

        var chosenSkillId = monsterConfig.SkillIds.Count > 1 && Random.Shared.Next(100) < 25 ? monsterConfig.SkillIds[1] : 9001;
        StepChaseOrAttack(aiEntity, target, chosenSkillId, 4.5f, nowMillis);
    }

    private void StepChaseOrAttack(MapEntity aiEntity, MapEntity target, int skillId, float attackRange, long nowMillis)
    {
        var dist = HorizontalDistance(aiEntity.PosX, aiEntity.PosZ, target.PosX, target.PosZ);
        if (dist <= attackRange)
        {
            HandleUseSkill(aiEntity, new MapUseSkillReq
            {
                SkillId = skillId,
                TargetEntityId = target.EntityId,
                CastPos = new Vector3Proto { X = target.PosX, Y = target.PosY, Z = target.PosZ },
                CastYaw = MathF.Atan2(target.PosX - aiEntity.PosX, target.PosZ - aiEntity.PosZ)
            }, nowMillis);
        }
        else if (!aiEntity.Numerics.HasState(NumericType.StateRoot))
        {
            StepTowards(aiEntity, target.PosX, target.PosZ, 0.25f);
        }
    }

    private void StepTowards(MapEntity entity, float targetX, float targetZ, float deltaSeconds)
    {
        var dx = targetX - entity.PosX;
        var dz = targetZ - entity.PosZ;
        var dist = MathF.Sqrt(dx * dx + dz * dz);
        if (dist <= 0.1f)
        {
            return;
        }
        var maxStep = (entity.MoveSpeedCmPerSec / 100f) * deltaSeconds;
        var step = MathF.Min(dist, maxStep);
        var nextX = entity.PosX + dx / dist * step;
        var nextZ = entity.PosZ + dz / dist * step;
        var (rx, ry, rz, _) = CollisionGrid.RaycastWalkable(entity.PosX, entity.PosZ, nextX, nextZ);
        MoveEntityAndSyncAoi(entity, rx, ry, rz, MathF.Atan2(dx, dz), moving: true, moveSource: 0);
    }

    // ==================== 掉落拾取、复活、副本结算与辅助方法 ====================

    private MapInternalResult HandlePickDrop(MapEntity playerEntity, MapPickItemReq pickReq, long nowMillis)
    {
        if (!Entities.TryGetValue(pickReq.DropEntityId, out var dropEntity) || dropEntity.EntityType != MapEntityType.EntityDrop)
        {
            return BuildActionResp(new MapPickItemResp { Code = ErrorCode.MapDropNotFound });
        }
        if (dropEntity.OwnerEntityId > 0L && dropEntity.OwnerEntityId != playerEntity.EntityId && dropEntity.DropProtectUntilMillis > nowMillis)
        {
            return BuildActionResp(new MapPickItemResp { Code = ErrorCode.MapDropProtected });
        }

        RemoveSimpleEntity(dropEntity.EntityId);
        _onPickDropItem(playerEntity.EntityId, new PlayerPickDropItemAsk
        {
            ItemId = dropEntity.DropItemId,
            Count = dropEntity.DropCount
        });
        return BuildActionResp(new MapPickItemResp
        {
            Code = ErrorCode.ErrOk,
            DropEntityId = dropEntity.EntityId,
            ItemId = dropEntity.DropItemId,
            Count = dropEntity.DropCount
        });
    }

    private MapInternalResult HandleRespawn(MapEntity playerEntity, MapRespawnReq respawnReq)
    {
        if (!playerEntity.IsDead)
        {
            return BuildActionResp(new MapRespawnResp { Code = ErrorCode.MapNotDead });
        }
        playerEntity.IsDead = false;
        playerEntity.Hp = playerEntity.MaxHp;
        playerEntity.Mp = playerEntity.MaxMp;

        var destX = respawnReq.RespawnType == 2 ? playerEntity.PosX : _mapConfig.SpawnX;
        var destZ = respawnReq.RespawnType == 2 ? playerEntity.PosZ : _mapConfig.SpawnZ;
        MoveEntityAndSyncAoi(playerEntity, destX, 0f, destZ, 0f, moving: false, moveSource: 0);
        BroadcastEntityStat(playerEntity);

        return BuildActionResp(new MapRespawnResp
        {
            Code = ErrorCode.ErrOk,
            MapId = MapId,
            Pos = new Vector3Proto { X = destX, Y = 0f, Z = destZ }
        });
    }

    private MapInternalResult HandleSetPkMode(MapEntity playerEntity, MapSetPkModeReq pkReq)
    {
        playerEntity.PkMode = Math.Clamp(pkReq.PkMode, 0, 2);
        return BuildActionResp(new MapSetPkModeResp { Code = ErrorCode.ErrOk, PkMode = playerEntity.PkMode });
    }

    private MapInternalResult HandleDropItemToGround(MapEntity playerEntity, int itemId, int count, long nowMillis)
    {
        SpawnDropItem(itemId, count, playerEntity.PosX + 1f, playerEntity.PosZ, 0L, nowMillis);
        return new MapInternalResult(true);
    }

    private MapInternalResult HandleSyncAttrs(MapEntity playerEntity, Google.Protobuf.Collections.RepeatedField<IntPair> baseAttrs)
    {
        ApplyBaseAttrs(playerEntity, baseAttrs);
        playerEntity.Hp = Math.Min(playerEntity.Hp, playerEntity.MaxHp);
        playerEntity.Mp = Math.Min(playerEntity.Mp, playerEntity.MaxMp);
        BroadcastEntityStat(playerEntity);
        PushNumericSync(playerEntity, includeFullAttrs: true);
        return new MapInternalResult(true);
    }

    private MapInternalResult HandleNearbyChat(MapEntity playerEntity, ChatMessageEntry chatEntry)
    {
        BroadcastToNearbyPlayers(playerEntity, new ChatMessagePush { Message = chatEntry }, includeSelf: true);
        return new MapInternalResult(true);
    }

    private MapInternalResult HandleGmSpawnMonster(MapEntity playerEntity, int monsterId)
    {
        var monsterConfig = _tables.TbMonsterConfig.GetOrDefault(monsterId > 0 ? monsterId : 1001);
        if (monsterConfig is null)
        {
            return new MapInternalResult(false, Message: "怪物配置不存在");
        }
        SpawnSingleMonster(monsterConfig, playerEntity.PosX + 3f, playerEntity.PosZ + 3f);
        return new MapInternalResult(true, Message: $"已在身旁刷出怪物 {monsterConfig.Name}");
    }

    private MapInternalResult HandleGmAddBuff(MapEntity playerEntity, int buffId, long nowMillis)
    {
        AddBuff(playerEntity, playerEntity, buffId, 1, 0, nowMillis);
        return new MapInternalResult(true, Message: $"已施加 Buff #{buffId}");
    }

    private MapInternalResult HandleMountToggle(MapEntity playerEntity, bool mountOn, int mountId)
    {
        if (mountOn && !_mapConfig.AllowMount)
        {
            return new MapInternalResult(false, ErrorCode: (int)ErrorCode.MountForbiddenInMap);
        }
        playerEntity.Mounted = mountOn;
        if (mountId > 0)
        {
            playerEntity.MountId = mountId;
        }
        BroadcastEntityStat(playerEntity);
        PushNumericSync(playerEntity, includeFullAttrs: false);
        return new MapInternalResult(true);
    }

    private MapInternalResult HandleInspectStats(MapEntity playerEntity)
    {
        var summary = $"HP={playerEntity.Hp}/{playerEntity.MaxHp}, ATK={playerEntity.Numerics.GetFinal(NumericType.Attack)}, MATK={playerEntity.Numerics.GetFinal(NumericType.MagicAttack)}, ARMOR_P={playerEntity.Numerics.GetFinal(NumericType.ArmorP)}, CRIT={playerEntity.Numerics.GetFinal(NumericType.CritRate)}, SHIELD={playerEntity.Buffs.TotalShield}, BUFFS={playerEntity.Buffs.Buffs.Count}";
        return new MapInternalResult(true, Message: summary);
    }

    private void SpawnInitialMonsters()
    {
        var spawnSpec = _mapConfig.MonsterSpawns;
        if (string.IsNullOrWhiteSpace(spawnSpec))
        {
            return;
        }
        foreach (var group in spawnSpec.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = group.Split(':');
            if (parts.Length < 4)
            {
                continue;
            }
            if (!int.TryParse(parts[0], out var monsterId)
                || !float.TryParse(parts[1], out var centerX)
                || !float.TryParse(parts[2], out var centerZ)
                || !int.TryParse(parts[3], out var count))
            {
                continue;
            }
            var monsterConfig = _tables.TbMonsterConfig.GetOrDefault(monsterId);
            if (monsterConfig is null)
            {
                continue;
            }
            for (var index = 0; index < count; index++)
            {
                var angle = index * (MathF.PI * 2f / Math.Max(1, count));
                var offset = count > 1 ? 3f : 0f;
                SpawnSingleMonster(monsterConfig, centerX + MathF.Cos(angle) * offset, centerZ + MathF.Sin(angle) * offset);
                if (!monsterConfig.IsDummy)
                {
                    _targetMonsters++;
                }
            }
        }
    }

    private void SpawnSingleMonster(MonsterConfig monsterConfig, float posX, float posZ)
    {
        var (clampedX, clampedY, clampedZ) = CollisionGrid.ClampPosition(posX, posZ);
        var scaleFactor = DungeonType == 3 && TowerFloor > 1 ? 1.0 + (TowerFloor - 1) * 0.25 : 1.0;
        var monsterEntity = new MapEntity
        {
            EntityId = _idService.NextRuntimeEntityId(),
            EntityType = MapEntityType.EntityMonster,
            ConfigId = monsterConfig.Id,
            Name = monsterConfig.Name,
            Level = monsterConfig.Level + Math.Max(0, TowerFloor - 1),
            PosX = clampedX,
            PosY = clampedY,
            PosZ = clampedZ,
            SpawnX = clampedX,
            SpawnZ = clampedZ,
            IsBoss = monsterConfig.IsBoss,
            IsDummy = monsterConfig.IsDummy
        };

        monsterEntity.Numerics.SetBase(NumericType.HpMax, (long)(monsterConfig.Hp * scaleFactor));
        monsterEntity.Numerics.SetBase(NumericType.Attack, (long)(monsterConfig.Attack * scaleFactor));
        monsterEntity.Numerics.SetBase(NumericType.MagicAttack, (long)(monsterConfig.Attack * scaleFactor));
        monsterEntity.Numerics.SetBase(NumericType.ArmorP, monsterConfig.ArmorP);
        monsterEntity.Numerics.SetBase(NumericType.ArmorM, monsterConfig.ArmorM);
        monsterEntity.Numerics.SetBase(NumericType.HitRate, 1000L);
        monsterEntity.Numerics.SetBase(NumericType.DodgeRate, monsterConfig.IsDummy ? 0L : 60L);
        monsterEntity.Numerics.SetBase(NumericType.CritRate, monsterConfig.IsDummy ? 0L : 80L);
        monsterEntity.Numerics.SetBase(NumericType.CritDamage, 750L);
        monsterEntity.Numerics.SetBase(NumericType.MoveSpeed, monsterConfig.MoveSpeed);
        monsterEntity.Hp = monsterEntity.MaxHp;

        Entities[monsterEntity.EntityId] = monsterEntity;
        var neighbors = AoiManager.AddEntity(monsterEntity.EntityId, MapEntityType.EntityMonster, clampedX, clampedZ);
        var enterPush = new MapEntityEnterPush();
        enterPush.Entities.Add(monsterEntity.ToBrief());
        foreach (var neighborId in neighbors)
        {
            if (Entities.TryGetValue(neighborId, out var neighbor) && neighbor.EntityType == MapEntityType.EntityPlayer)
            {
                _pushToPlayer(neighbor.EntityId, enterPush);
            }
        }
    }

    private void RespawnMonster(MapEntity monsterEntity)
    {
        monsterEntity.IsDead = false;
        monsterEntity.RespawnAtMillis = 0L;
        monsterEntity.Hp = monsterEntity.MaxHp;
        monsterEntity.PosX = monsterEntity.SpawnX;
        monsterEntity.PosY = 0f;
        monsterEntity.PosZ = monsterEntity.SpawnZ;
        monsterEntity.Yaw = 0f;
        monsterEntity.ThreatTable.Clear();
        monsterEntity.BossDamageStats.Clear();

        var neighbors = AoiManager.AddEntity(monsterEntity.EntityId, MapEntityType.EntityMonster, monsterEntity.PosX, monsterEntity.PosZ);
        if (neighbors.Count > 0)
        {
            var enterPush = new MapEntityEnterPush();
            enterPush.Entities.Add(monsterEntity.ToBrief());
            foreach (var neighborId in neighbors)
            {
                if (Entities.TryGetValue(neighborId, out var neighbor) && neighbor.EntityType == MapEntityType.EntityPlayer)
                {
                    _pushToPlayer(neighbor.EntityId, enterPush);
                }
            }
        }
    }

    private void SpawnPetForPlayer(MapEntity owner, int petId, int petLevel)
    {
        var growthConfig = _tables.TbGrowthConfig.GetOrDefault(petId);
        var petName = growthConfig?.Name ?? "战斗灵宠";
        var petEntity = new MapEntity
        {
            EntityId = _idService.NextRuntimeEntityId(),
            EntityType = MapEntityType.EntitySummon,
            ConfigId = petId,
            Name = $"{owner.Name}的{petName}",
            Level = Math.Max(1, petLevel),
            OwnerEntityId = owner.EntityId,
            PosX = owner.PosX + 1.5f,
            PosZ = owner.PosZ + 1.5f
        };
        petEntity.Numerics.SetBase(NumericType.HpMax, Math.Max(400L, owner.MaxHp / 2));
        petEntity.Numerics.SetBase(NumericType.Attack, Math.Max(40L, owner.Numerics.GetFinal(NumericType.Attack) * 450 / 1000));
        petEntity.Numerics.SetBase(NumericType.HitRate, 1000L);
        petEntity.Numerics.SetBase(NumericType.MoveSpeed, owner.MoveSpeedCmPerSec);
        petEntity.Hp = petEntity.MaxHp;

        Entities[petEntity.EntityId] = petEntity;
        AoiManager.AddEntity(petEntity.EntityId, MapEntityType.EntitySummon, petEntity.PosX, petEntity.PosZ);
    }

    private void SpawnSummonEntity(MapEntity owner, int summonCfgId, int durationMs, int inheritAtkPct, int inheritHpPct, long nowMillis)
    {
        var summonEntity = new MapEntity
        {
            EntityId = _idService.NextRuntimeEntityId(),
            EntityType = MapEntityType.EntitySummon,
            ConfigId = summonCfgId,
            Name = $"{owner.Name}的灵狼",
            Level = owner.Level,
            OwnerEntityId = owner.EntityId,
            PosX = owner.PosX + 2f,
            PosZ = owner.PosZ + 2f,
            ExpireAtMillis = nowMillis + durationMs
        };
        summonEntity.Numerics.SetBase(NumericType.HpMax, Math.Max(300L, owner.MaxHp * inheritHpPct / 1000L));
        summonEntity.Numerics.SetBase(NumericType.Attack, Math.Max(50L, owner.Numerics.GetFinal(NumericType.Attack) * inheritAtkPct / 1000L));
        summonEntity.Numerics.SetBase(NumericType.HitRate, 1000L);
        summonEntity.Numerics.SetBase(NumericType.MoveSpeed, 520L);
        summonEntity.Hp = summonEntity.MaxHp;

        Entities[summonEntity.EntityId] = summonEntity;
        var neighbors = AoiManager.AddEntity(summonEntity.EntityId, MapEntityType.EntitySummon, summonEntity.PosX, summonEntity.PosZ);
        var enterPush = new MapEntityEnterPush();
        enterPush.Entities.Add(summonEntity.ToBrief());
        foreach (var neighborId in neighbors)
        {
            if (Entities.TryGetValue(neighborId, out var neighbor) && neighbor.EntityType == MapEntityType.EntityPlayer)
            {
                _pushToPlayer(neighbor.EntityId, enterPush);
            }
        }
    }

    private void SpawnDropItem(int itemId, int count, float posX, float posZ, long ownerRoleId, long nowMillis)
    {
        var itemConfig = _tables.TbItemConfig.GetOrDefault(itemId);
        var dropEntity = new MapEntity
        {
            EntityId = _idService.NextRuntimeEntityId(),
            EntityType = MapEntityType.EntityDrop,
            ConfigId = itemId,
            Name = itemConfig?.Name ?? $"道具#{itemId}",
            OwnerEntityId = ownerRoleId,
            PosX = posX,
            PosZ = posZ,
            DropItemId = itemId,
            DropCount = count,
            DropProtectUntilMillis = nowMillis + 15_000L,
            ExpireAtMillis = nowMillis + 60_000L
        };
        Entities[dropEntity.EntityId] = dropEntity;
        var neighbors = AoiManager.AddEntity(dropEntity.EntityId, MapEntityType.EntityDrop, posX, posZ);
        var enterPush = new MapEntityEnterPush();
        enterPush.Entities.Add(dropEntity.ToBrief());
        foreach (var neighborId in neighbors)
        {
            if (Entities.TryGetValue(neighborId, out var neighbor) && neighbor.EntityType == MapEntityType.EntityPlayer)
            {
                _pushToPlayer(neighbor.EntityId, enterPush);
            }
        }
    }

    private void CheckDungeonClear(long nowMillis)
    {
        if (_dungeonStage != 2 || _targetMonsters <= 0 || _killedMonsters < _targetMonsters)
        {
            return;
        }
        _dungeonStage = 3;
        var dungeonConfig = _tables.TbDungeonConfig.GetOrDefault(DungeonId);
        var statePush = BuildDungeonStatePush(nowMillis);
        statePush.StarRating = 3;
        if (dungeonConfig is not null && dungeonConfig.RewardItemId > 0)
        {
            statePush.RewardItems.Add(new IntPair { Key = dungeonConfig.RewardItemId, Value = dungeonConfig.RewardItemCount });
        }

        foreach (var player in Entities.Values.Where(entity => entity.EntityType == MapEntityType.EntityPlayer))
        {
            _pushToPlayer(player.EntityId, statePush);
            var rewardAsk = new PlayerDungeonClearRewardAsk
            {
                DungeonId = DungeonId,
                TowerFloor = TowerFloor,
                ExpReward = dungeonConfig?.RewardExp ?? 300L,
                GoldReward = dungeonConfig?.RewardGold ?? 1000L
            };
            if (dungeonConfig is not null && dungeonConfig.RewardItemId > 0)
            {
                rewardAsk.Rewards.Add(new IntPair { Key = dungeonConfig.RewardItemId, Value = dungeonConfig.RewardItemCount });
            }
            _onDungeonClearReward(player.EntityId, rewardAsk);
        }
    }

    private void SettleArenaMatch(long winnerRoleId, long loserRoleId)
    {
        if (_dungeonStage != 2)
        {
            return;
        }
        _dungeonStage = 3;
        _onArenaSettle(winnerRoleId, new PlayerArenaSettleAsk { DungeonType = DungeonType, Victory = true });
        _onArenaSettle(loserRoleId, new PlayerArenaSettleAsk { DungeonType = DungeonType, Victory = false });
    }

    private MapDungeonStatePush BuildDungeonStatePush(long nowMillis)
    {
        return new MapDungeonStatePush
        {
            DungeonId = DungeonId,
            Stage = _dungeonStage,
            CurrentWave = Math.Max(1, TowerFloor),
            TotalWaves = 1,
            RemainingSec = (int)Math.Max(0L, (_dungeonEndAtMillis - nowMillis) / 1000L),
            KilledMonsters = _killedMonsters,
            TargetMonsters = _targetMonsters
        };
    }

    private void RemoveSimpleEntity(long entityId)
    {
        if (!Entities.Remove(entityId))
        {
            return;
        }
        var neighbors = AoiManager.RemoveEntity(entityId);
        var leavePush = new MapEntityLeavePush();
        leavePush.EntityIds.Add(entityId);
        foreach (var neighborId in neighbors)
        {
            if (Entities.TryGetValue(neighborId, out var neighbor) && neighbor.EntityType == MapEntityType.EntityPlayer)
            {
                _pushToPlayer(neighbor.EntityId, leavePush);
            }
        }
    }

    private void CancelPendingCasts(MapEntity entity)
    {
        if (entity.ActiveCastTaskId > 0L)
        {
            Scheduler.Cancel(entity.ActiveCastTaskId);
            entity.ActiveCastTaskId = 0L;
        }
        if (entity.ActiveChannelTaskId > 0L)
        {
            Scheduler.Cancel(entity.ActiveChannelTaskId);
            entity.ActiveChannelTaskId = 0L;
        }
    }

    private bool IsValidFactionTarget(MapEntity caster, MapEntity target, int targetFaction)
    {
        if (target.IsDead || target.EntityType == MapEntityType.EntityDrop || target.EntityType == MapEntityType.EntityNpc)
        {
            return false;
        }
        if (targetFaction == 4)
        {
            return caster.EntityId == target.EntityId;
        }

        var isSameSide = IsSameFaction(caster, target);
        if (targetFaction == 2 || targetFaction == 3)
        {
            return isSameSide && (targetFaction == 2 || caster.EntityId != target.EntityId);
        }

        if (isSameSide)
        {
            return false;
        }
        // 安全区内禁止玩家 PVP（允许攻击测试木桩与怪物）
        if (CollisionGrid.IsSafeZone && caster.EntityType == MapEntityType.EntityPlayer && target.EntityType == MapEntityType.EntityPlayer)
        {
            return false;
        }
        // 非竞技场且和平模式下不伤害其他玩家
        if (DungeonType != 4 && DungeonType != 5 && caster.EntityType == MapEntityType.EntityPlayer && target.EntityType == MapEntityType.EntityPlayer && caster.PkMode == 0)
        {
            return false;
        }
        return true;
    }

    private static bool IsSameFaction(MapEntity left, MapEntity right)
    {
        if (left.EntityId == right.EntityId)
        {
            return true;
        }
        if (left.EntityType == MapEntityType.EntitySummon && left.OwnerEntityId == right.EntityId)
        {
            return true;
        }
        if (right.EntityType == MapEntityType.EntitySummon && right.OwnerEntityId == left.EntityId)
        {
            return true;
        }
        if (left.EntityType == MapEntityType.EntityMonster && right.EntityType == MapEntityType.EntityMonster)
        {
            return true;
        }
        if (left.EntityType == MapEntityType.EntityPlayer && right.EntityType == MapEntityType.EntityPlayer)
        {
            if (left.TeamId > 0L && left.TeamId == right.TeamId)
            {
                return true;
            }
            if (left.PkMode == 1 && left.GuildId > 0L && left.GuildId == right.GuildId)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsBackAttack(MapEntity attacker, MapEntity defender)
    {
        var toAttackerX = attacker.PosX - defender.PosX;
        var toAttackerZ = attacker.PosZ - defender.PosZ;
        var len = MathF.Sqrt(toAttackerX * toAttackerX + toAttackerZ * toAttackerZ);
        if (len < 0.1f)
        {
            return false;
        }
        var defForwardX = MathF.Sin(defender.Yaw);
        var defForwardZ = MathF.Cos(defender.Yaw);
        var dot = (toAttackerX * defForwardX + toAttackerZ * defForwardZ) / len;
        return dot < -0.5f;
    }

    private static (int Charges, long NextRecoverAt) GetAndRefreshCharges(MapEntity caster, SkillConfig skillConfig, long nowMillis, long cdrPct)
    {
        if (!caster.SkillCharges.TryGetValue(skillConfig.Id, out var chargeState))
        {
            return (skillConfig.MaxCharges, 0L);
        }
        var recoverMs = Math.Max(500L, (long)(skillConfig.ChargeRecoverMs * (1000L - cdrPct) / 1000L));
        var charges = chargeState.Charges;
        var nextAt = chargeState.NextChargeAtMillis;
        while (charges < skillConfig.MaxCharges && nextAt > 0L && nowMillis >= nextAt)
        {
            charges++;
            nextAt = charges < skillConfig.MaxCharges ? nextAt + recoverMs : 0L;
        }
        caster.SkillCharges[skillConfig.Id] = (charges, nextAt);
        return (charges, nextAt);
    }

    private static void ApplyBaseAttrs(MapEntity entity, IEnumerable<IntPair> baseAttrs)
    {
        foreach (var pair in baseAttrs)
        {
            entity.Numerics.SetBase((NumericType)pair.Key, pair.Value);
        }
        if (entity.Numerics.GetFinal(NumericType.HitRate) <= 0L)
        {
            entity.Numerics.SetBase(NumericType.HitRate, 1000L);
        }
        if (entity.Numerics.GetFinal(NumericType.CritDamage) <= 0L)
        {
            entity.Numerics.SetBase(NumericType.CritDamage, 750L);
        }
    }

    private void BroadcastSkillCast(
        MapEntity caster,
        SkillConfig skillConfig,
        long targetEntityId,
        float castPosX,
        float castPosZ,
        float castYaw,
        IEnumerable<SkillHitEntry> hits)
    {
        var castPush = new MapSkillCastPush
        {
            CasterEntityId = caster.EntityId,
            SkillId = skillConfig.Id,
            FxType = skillConfig.FxType,
            TargetEntityId = targetEntityId,
            CastPos = new Vector3Proto { X = castPosX, Y = 0f, Z = castPosZ },
            CastYaw = castYaw,
            ActionTimeMs = skillConfig.ActionTimeMs
        };
        castPush.Hits.AddRange(hits);
        BroadcastToNearbyPlayers(caster, castPush, includeSelf: true);
    }

    private void BroadcastBuffChange(MapEntity target, BuffInstance? added, long removedId)
    {
        var push = new MapBuffChangePush { EntityId = target.EntityId };
        if (added is not null)
        {
            push.Added.Add(added.ToProto());
        }
        if (removedId > 0L)
        {
            push.RemovedIds.Add(removedId);
        }
        BroadcastToNearbyPlayers(target, push, includeSelf: true);
    }

    private void BroadcastEntityStat(MapEntity entity)
    {
        var statPush = new MapEntityStatPush
        {
            EntityId = entity.EntityId,
            Hp = entity.Hp,
            MaxHp = entity.MaxHp,
            Mp = entity.Mp,
            MaxMp = entity.MaxMp,
            Level = entity.Level,
            TitleId = entity.TitleId,
            FashionId = entity.FashionId,
            WingLevel = entity.WingLevel,
            MountId = entity.Mounted ? entity.MountId : 0
        };
        BroadcastToNearbyPlayers(entity, statPush, includeSelf: true);
    }

    private void PushNumericSync(MapEntity entity, bool includeFullAttrs)
    {
        var syncPush = new MapNumericSyncPush
        {
            EntityId = entity.EntityId,
            Shield = entity.Buffs.TotalShield,
            StateFlags = entity.Numerics.ComputeStateFlagsMask(),
            MoveSpeed = entity.MoveSpeedCmPerSec
        };
        BroadcastToNearbyPlayers(entity, syncPush, includeSelf: !includeFullAttrs);

        if (includeFullAttrs && entity.EntityType == MapEntityType.EntityPlayer)
        {
            foreach (var pair in entity.Numerics.ExportSnapshot())
            {
                syncPush.Attrs.Add(new IntPair { Key = pair.Key, Value = pair.Value });
            }
            _pushToPlayer(entity.EntityId, syncPush);
        }
    }

    private void PushCorrectPos(MapEntity playerEntity, string reason)
    {
        _pushToPlayer(playerEntity.EntityId, new MapCorrectPosPush
        {
            Pos = new Vector3Proto { X = playerEntity.PosX, Y = playerEntity.PosY, Z = playerEntity.PosZ },
            Yaw = playerEntity.Yaw,
            Reason = reason
        });
    }

    private void BroadcastToNearbyPlayers(MapEntity centerEntity, IMessage pushMessage, bool includeSelf)
    {
        var nearbyPlayers = AoiManager.QueryNearbyPlayers(centerEntity.PosX, centerEntity.PosZ, excludeEntityId: centerEntity.EntityId);
        foreach (var playerId in nearbyPlayers)
        {
            _pushToPlayer(playerId, pushMessage);
        }
        if (includeSelf && centerEntity.EntityType == MapEntityType.EntityPlayer)
        {
            _pushToPlayer(centerEntity.EntityId, pushMessage);
        }
    }

    private static MapInternalResult BuildActionResp(IMessage respMessage)
    {
        return new MapInternalResult(true, Resp: respMessage);
    }

    private static float HorizontalDistance(float x1, float z1, float x2, float z2)
    {
        var dx = x2 - x1;
        var dz = z2 - z1;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private static List<int> ParseIdList(string rawText)
    {
        var list = new List<int>();
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return list;
        }
        foreach (var item in rawText.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(item, out var parsed) && parsed > 0)
            {
                list.Add(parsed);
            }
        }
        return list;
    }
}
