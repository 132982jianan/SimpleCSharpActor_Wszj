using Common.Di;
using Game.ClientMessage;
using Game.Modules.DungeonPvp;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.DungeonPvp.Handler;

/// <summary>世界 Boss 列表查询处理器</summary>
public sealed class WorldBossListHandler : IPlayerRequestHandler<WorldBossListReq>
{
    [Inject] private DungeonPvpService _dungeonPvpService = null!;

    public Task HandleAsync(PlayerActor playerActor, WorldBossListReq worldBossListReq)
    {
        return _dungeonPvpService.HandleWorldBossListAsync(playerActor, worldBossListReq);
    }
}