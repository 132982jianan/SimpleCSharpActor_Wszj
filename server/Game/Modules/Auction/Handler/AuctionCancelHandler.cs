using Common.Di;
using Game.ClientMessage;
using Game.Modules.Auction;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Auction.Handler;

/// <summary>下架本人拍品处理器</summary>
public sealed class AuctionCancelHandler : IPlayerRequestHandler<AuctionCancelReq>
{
    [Inject] private AuctionClientService _auctionClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, AuctionCancelReq auctionCancelReq)
    {
        return _auctionClientService.HandleAuctionCancelAsync(playerActor, auctionCancelReq);
    }
}