using Common.Di;
using Game.ClientMessage;
using Game.Modules.DungeonPvp;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.DungeonPvp.Handler;

/// <summary>无尽爬塔操作处理器</summary>
public sealed class TowerActionHandler : IPlayerRequestHandler<TowerActionReq>
{
    [Inject] private DungeonPvpService _dungeonPvpService = null!;

    public Task HandleAsync(PlayerActor playerActor, TowerActionReq towerActionReq)
    {
        return _dungeonPvpService.HandleTowerActionAsync(playerActor, towerActionReq);
    }
}