using Common.Di;
using Game.ClientMessage;
using Game.Modules.DungeonPvp;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.DungeonPvp.Handler;

/// <summary>离开当前副本处理器</summary>
public sealed class DungeonLeaveHandler : IPlayerRequestHandler<DungeonLeaveReq>
{
    [Inject] private DungeonPvpService _dungeonPvpService = null!;

    public Task HandleAsync(PlayerActor playerActor, DungeonLeaveReq dungeonLeaveReq)
    {
        return _dungeonPvpService.HandleDungeonLeaveAsync(playerActor, dungeonLeaveReq);
    }
}