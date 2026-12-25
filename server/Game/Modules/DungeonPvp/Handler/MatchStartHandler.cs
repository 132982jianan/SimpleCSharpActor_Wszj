using Common.Di;
using Game.ClientMessage;
using Game.Modules.DungeonPvp;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.DungeonPvp.Handler;

/// <summary>开始跨服匹配处理器</summary>
public sealed class MatchStartHandler : IPlayerRequestHandler<MatchStartReq>
{
    [Inject] private DungeonPvpService _dungeonPvpService = null!;

    public Task HandleAsync(PlayerActor playerActor, MatchStartReq matchStartReq)
    {
        return _dungeonPvpService.HandleMatchStartAsync(playerActor, matchStartReq);
    }
}