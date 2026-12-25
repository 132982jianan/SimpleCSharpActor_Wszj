using Common.Di;
using Common.Service;
using Game.Modules.DungeonPvp.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.DungeonPvp;

/*
 功能：副本、爬塔、跨服匹配与世界 Boss 对外唯一服务入口，统一将玩法请求委托至 DungeonPvpManager 编排。
 */
public sealed class DungeonPvpService : IService
{
    [Inject] private DungeonPvpManager _dungeonPvpManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）创建动态副本地图并切入目标副本。
     */
    public Task HandleDungeonEnterAsync(PlayerActor playerActor, DungeonEnterReq req)
    {
        return _dungeonPvpManager.HandleDungeonEnterAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor / 归属本服 Game）离开当前副本并返回主城安全点。
     */
    public Task HandleDungeonLeaveAsync(PlayerActor playerActor, DungeonLeaveReq req)
    {
        return _dungeonPvpManager.HandleDungeonLeaveAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor）处理无尽爬塔扫荡领奖或挑战指定层数。
     */
    public Task HandleTowerActionAsync(PlayerActor playerActor, TowerActionReq req)
    {
        return _dungeonPvpManager.HandleTowerActionAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.MatchActor）发起跨服副本或竞技场匹配。
     */
    public Task HandleMatchStartAsync(PlayerActor playerActor, MatchStartReq req)
    {
        return _dungeonPvpManager.HandleMatchStartAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.MatchActor）取消跨服副本或竞技场匹配队列。
     */
    public Task HandleMatchCancelAsync(PlayerActor playerActor, MatchCancelReq req)
    {
        return _dungeonPvpManager.HandleMatchCancelAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.WorldBossActor）查询世界 Boss 刷新与血量列表。
     */
    public Task HandleWorldBossListAsync(PlayerActor playerActor, WorldBossListReq req)
    {
        return _dungeonPvpManager.HandleWorldBossListAsync(playerActor, req);
    }
}
