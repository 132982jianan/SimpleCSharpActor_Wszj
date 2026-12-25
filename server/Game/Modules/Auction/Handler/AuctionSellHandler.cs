using Common.Di;
using Game.ClientMessage;
using Game.Modules.Auction;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Auction.Handler;

/// <summary>拍卖行上架物品处理器</summary>
public sealed class AuctionSellHandler : IPlayerRequestHandler<AuctionSellReq>
{
    [Inject] private AuctionClientService _auctionClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, AuctionSellReq auctionSellReq)
    {
        return _auctionClientService.HandleAuctionSellAsync(playerActor, auctionSellReq);
    }
}