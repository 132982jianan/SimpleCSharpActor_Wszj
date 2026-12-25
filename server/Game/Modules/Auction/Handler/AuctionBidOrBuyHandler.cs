using Common.Di;
using Game.ClientMessage;
using Game.Modules.Auction;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Auction.Handler;

/// <summary>拍卖行竞拍或一口价处理器</summary>
public sealed class AuctionBidOrBuyHandler : IPlayerRequestHandler<AuctionBidOrBuyReq>
{
    [Inject] private AuctionClientService _auctionClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, AuctionBidOrBuyReq auctionBidOrBuyReq)
    {
        return _auctionClientService.HandleAuctionBidOrBuyAsync(playerActor, auctionBidOrBuyReq);
    }
}