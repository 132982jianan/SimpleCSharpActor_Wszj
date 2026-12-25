using Common.Context;
using Common.Di;
using Common.Modules.Config;
using Common.Rpc;
using Game.Modules.Map;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Game.Modules.DungeonPvp.Manager;

/*
 功能：单人副本、无尽爬塔、跨服副本/竞技场匹配与世界 Boss 查询管理器，负责协调同进程 MapActor 动态建图与 Center 匹配/Boss 服务。
 */
public sealed class DungeonPvpManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private MapService _mapService = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private Cluster _cluster = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）校验副本配置并创建动态副本地图实例，离开原地图后更新坐标并下发切图指令。
     */
    public async Task HandleDungeonEnterAsync(PlayerActor playerActor, DungeonEnterReq enterReq)
    {
        // 1. 校验副本配置存在性及跨服节点合法性
        var state = playerActor.MustState();
        var role = state.DbRole;
        var dungeonCfg = _mmoConfigModule.Tables.TbDungeonConfig.GetOrDefault(enterReq.DungeonId);
        if (dungeonCfg is null)
        {
            _playerService.PushToPlayer(state, new DungeonEnterResp { Code = ErrorCode.DungeonNotFound });
            return;
        }
        if (dungeonCfg.IsCross && !NodeContext.IsCrossGame)
        {
            _playerService.PushToPlayer(state, new DungeonEnterResp { Code = ErrorCode.ErrInvalidParam });
            return;
        }

        // 2. 在本地节点创建动态副本地图实例
        var created = await _mapService.CreateDynamicMapAsync(
            dungeonCfg.MapId,
            dungeonCfg.DungeonId,
            dungeonCfg.DungeonType,
            towerFloor: 0,
            creatorRoleId: role.RoleId);
        if (!created.Ok)
        {
            _playerService.PushToPlayer(state, new DungeonEnterResp { Code = ErrorCode.ErrServerBusy });
            return;
        }

        // 3. 离开旧地图实例并更新角色位置与当前地图实例引用
        if (state.CurrentMapInstanceId > 0L)
        {
            await _mapService.LeaveMapAsync(state.CurrentMapInstanceId, role.RoleId);
        }
        role.MapId = dungeonCfg.MapId;
        role.PosX = created.SpawnX;
        role.PosY = 0f;
        role.PosZ = created.SpawnZ;
        state.CurrentMapInstanceId = created.MapInstanceId;
        state.CurrentLineId = created.LineId;
        state.Dirty = true;

        // 4. 推送进入副本回包与切图通知，驱动客户端发起 MapEnterReq
        _playerService.PushToPlayer(state, new DungeonEnterResp { Code = ErrorCode.ErrOk, DungeonId = dungeonCfg.DungeonId });
        _playerService.PushToPlayer(state, new MapSwitchPush
        {
            MapId = dungeonCfg.MapId,
            MapInstanceId = created.MapInstanceId,
            LineId = created.LineId,
            Pos = new Vector3Proto { X = created.SpawnX, Y = 0f, Z = created.SpawnZ }
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor / 归属本服 Game）离开当前副本并返回主城安全点：跨服节点触发切服回本服，本服节点同进程切回公共分线。
     */
    public async Task HandleDungeonLeaveAsync(PlayerActor playerActor, DungeonLeaveReq leaveReq)
    {
        // 1. 解析角色回城安全点坐标（默认回退至 101 主城）
        var state = playerActor.MustState();
        var role = state.DbRole;
        var homeMapId = role.HomeMapId > 0 ? role.HomeMapId : 101;
        var homeX = role.HomePosX > 0 ? role.HomePosX : 50f;
        var homeZ = role.HomePosZ > 0 ? role.HomePosZ : 50f;

        // 2. 若当前处于跨服节点，则直接发起跨服切出流程返回归属本服
        if (NodeContext.IsCrossGame)
        {
            _playerService.PushToPlayer(state, new DungeonLeaveResp { Code = ErrorCode.ErrOk, CrossTransfer = true });
            await _playerService.ExecuteCrossTransferOutAsync(
                playerActor,
                role.SectorId,
                homeMapId,
                0L,
                1,
                homeX,
                0f,
                homeZ,
                string.Empty,
                isCross: false);
            return;
        }

        // 3. 本服节点直接路由回主城公共分线并离开当前副本地图
        var route = await _mapService.RouteLocalPublicLineAsync(homeMapId);
        if (state.CurrentMapInstanceId > 0L)
        {
            await _mapService.LeaveMapAsync(state.CurrentMapInstanceId, role.RoleId);
        }
        role.MapId = homeMapId;
        role.PosX = homeX;
        role.PosZ = homeZ;
        state.CurrentMapInstanceId = route.MapInstanceId;
        state.CurrentLineId = route.LineId;
        state.Dirty = true;

        // 4. 推送退出副本回包与切图通知
        _playerService.PushToPlayer(state, new DungeonLeaveResp { Code = ErrorCode.ErrOk, CrossTransfer = false });
        _playerService.PushToPlayer(state, new MapSwitchPush
        {
            MapId = homeMapId,
            MapInstanceId = route.MapInstanceId,
            LineId = route.LineId,
            Pos = new Vector3Proto { X = homeX, Y = 0f, Z = homeZ }
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）处理无尽爬塔请求：扫荡直接按最高层数结算奖励，挑战则创建对应层动态爬塔地图并切入。
     */
    public async Task HandleTowerActionAsync(PlayerActor playerActor, TowerActionReq towerReq)
    {
        // 1. 分流处理扫荡请求（ActionType == 2）：校验已通关层数并发放金币与强化石奖励
        var state = playerActor.MustState();
        var role = state.DbRole;
        if (towerReq.ActionType == 2)
        {
            if (role.TowerMaxFloor <= 0)
            {
                _playerService.PushToPlayer(state, new TowerActionResp { Code = ErrorCode.TowerFloorInvalid });
                return;
            }
            var goldGain = role.TowerMaxFloor * 400L;
            var stoneGain = Math.Max(1, role.TowerMaxFloor);
            _playerService.AddCurrency(role, CurrencyType.CurrencyGold, goldGain);
            await _playerService.AddItemToBagAsync(state, 2001, stoneGain, bound: false);
            _playerService.PushCurrencyUpdate(state);

            var sweepResp = new TowerActionResp
            {
                Code = ErrorCode.ErrOk,
                CurrentFloor = role.TowerMaxFloor,
                MaxClearedFloor = role.TowerMaxFloor
            };
            sweepResp.Rewards.Add(new IntPair { Key = -(int)CurrencyType.CurrencyGold, Value = goldGain });
            sweepResp.Rewards.Add(new IntPair { Key = 2001, Value = stoneGain });
            _playerService.PushToPlayer(state, sweepResp);
            return;
        }

        // 2. 校验目标挑战层数不得越级超过历史最高层 + 1
        var targetFloor = towerReq.TargetFloor > 0 ? towerReq.TargetFloor : role.TowerMaxFloor + 1;
        if (targetFloor > role.TowerMaxFloor + 1)
        {
            _playerService.PushToPlayer(state, new TowerActionResp { Code = ErrorCode.TowerFloorInvalid });
            return;
        }

        // 3. 创建爬塔动态地图实例，离开旧地图并切换角色所在位置
        var created = await _mapService.CreateDynamicMapAsync(303, 3, 3, targetFloor, role.RoleId);
        if (!created.Ok)
        {
            _playerService.PushToPlayer(state, new TowerActionResp { Code = ErrorCode.ErrServerBusy });
            return;
        }
        if (state.CurrentMapInstanceId > 0L)
        {
            await _mapService.LeaveMapAsync(state.CurrentMapInstanceId, role.RoleId);
        }
        role.MapId = 303;
        role.PosX = created.SpawnX;
        role.PosZ = created.SpawnZ;
        state.CurrentMapInstanceId = created.MapInstanceId;
        state.CurrentLineId = 1;

        // 4. 推送爬塔进入回包与切图通知
        _playerService.PushToPlayer(state, new TowerActionResp
        {
            Code = ErrorCode.ErrOk,
            CurrentFloor = targetFloor,
            MaxClearedFloor = role.TowerMaxFloor
        });
        _playerService.PushToPlayer(state, new MapSwitchPush
        {
            MapId = 303,
            MapInstanceId = created.MapInstanceId,
            LineId = 1,
            Pos = new Vector3Proto { X = created.SpawnX, Y = 0f, Z = created.SpawnZ }
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.MatchActor）向 Center 匹配中心发起跨服副本或竞技场排队匹配并下发回执。
     */
    public async Task HandleMatchStartAsync(PlayerActor playerActor, MatchStartReq matchReq)
    {
        // 1. 携带角色区服与当前节点信息调用 Center.MatchActor 加入匹配队列
        var state = playerActor.MustState();
        var role = state.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.MatchStartAsync(new CenterMatchStartAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                CurrentNodeId = NodeContext.NodeId.Id,
                RoleName = role.Name,
                Req = matchReq
            }, callOptions));

        // 2. 下发排队成功结果或错误码给客户端
        if (answer is { Ok: true, Resp: not null })
        {
            _playerService.PushToPlayer(state, answer.Resp);
        }
        else
        {
            _playerService.PushToPlayer(state, new MatchStartResp
            {
                Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy)
            });
        }
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.MatchActor）向 Center 匹配中心请求取消当前排队并将结果下发客户端。
     */
    public async Task HandleMatchCancelAsync(PlayerActor playerActor, MatchCancelReq cancelReq)
    {
        // 1. 调用 Center.MatchActor 退出匹配队列
        var state = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.MatchCancelAsync(new CenterMatchCancelAsk
            {
                RoleId = state.DbRole.RoleId,
                Req = cancelReq
            }, callOptions));

        // 2. 下发取消匹配回执或默认未在队列错误码
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new MatchCancelResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.MatchNotInQueue) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.WorldBossActor）向 Center 世界 Boss 管理器查询本服与跨服 Boss 状态列表并下发客户端。
     */
    public async Task HandleWorldBossListAsync(PlayerActor playerActor, WorldBossListReq listReq)
    {
        // 1. 调用 Center.WorldBossActor 获取世界 Boss 列表快照
        var state = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.WorldBossListAsync(new CenterWorldBossListAsk
            {
                RoleId = state.DbRole.RoleId,
                SectorId = state.DbRole.SectorId
            }, callOptions));

        // 2. 将世界 Boss 列表或降级错误码推送给玩家
        if (answer is { Ok: true, Resp: not null })
        {
            _playerService.PushToPlayer(state, answer.Resp);
        }
        else
        {
            _playerService.PushToPlayer(state, new WorldBossListResp { Code = ErrorCode.ErrServerBusy });
        }
    }
}
