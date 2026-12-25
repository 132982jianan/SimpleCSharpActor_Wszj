using Common.Di;
using Game.ClientMessage;
using Game.Modules.DungeonPvp;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.DungeonPvp.Handler;

/// <summary>进入单人副本处理器</summary>
public sealed class DungeonEnterHandler : IPlayerRequestHandler<DungeonEnterReq>
{
    [Inject] private DungeonPvpService _dungeonPvpService = null!;

    public Task HandleAsync(PlayerActor playerActor, DungeonEnterReq dungeonEnterReq)
    {
        return _dungeonPvpService.HandleDungeonEnterAsync(playerActor, dungeonEnterReq);
    }
}