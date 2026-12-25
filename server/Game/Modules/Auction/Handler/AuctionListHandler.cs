using Common.Di;
using Game.ClientMessage;
using Game.Modules.Auction;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Auction.Handler;

/// <summary>拍卖行列表检索处理器</summary>
public sealed class AuctionListHandler : IPlayerRequestHandler<AuctionListReq>
{
    [Inject] private AuctionClientService _auctionClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, AuctionListReq auctionListReq)
    {
        return _auctionClientService.HandleAuctionListAsync(playerActor, auctionListReq);
    }
}