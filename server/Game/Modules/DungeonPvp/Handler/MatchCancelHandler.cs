using Common.Di;
using Game.ClientMessage;
using Game.Modules.DungeonPvp;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.DungeonPvp.Handler;

/// <summary>取消跨服匹配处理器</summary>
public sealed class MatchCancelHandler : IPlayerRequestHandler<MatchCancelReq>
{
    [Inject] private DungeonPvpService _dungeonPvpService = null!;

    public Task HandleAsync(PlayerActor playerActor, MatchCancelReq matchCancelReq)
    {
        return _dungeonPvpService.HandleMatchCancelAsync(playerActor, matchCancelReq);
    }
}