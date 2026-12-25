using Common.Di;
using Game.ClientMessage;
using Game.Modules.Rank;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Rank.Handler;

/// <summary>多维排行榜查询处理器</summary>
public sealed class RankListHandler : IPlayerRequestHandler<RankListReq>
{
    [Inject] private RankService _rankService = null!;

    public Task HandleAsync(PlayerActor playerActor, RankListReq rankListReq)
    {
        return _rankService.HandleRankListAsync(playerActor, rankListReq);
    }
}