using Common.Di;
using Common.Service;
using Game.Modules.Auction.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Auction;

/*
 功能：Game 侧拍卖行对外唯一服务入口，统一将玩家拍卖行请求委托至 AuctionClientManager 编排。
 */
public sealed class AuctionClientService : IService
{
    [Inject] private AuctionClientManager _auctionClientManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.AuctionActor）查询拍卖行商品列表。
     */
    public Task HandleAuctionListAsync(PlayerActor playerActor, AuctionListReq req)
    {
        return _auctionClientManager.HandleAuctionListAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.AuctionActor）校验并预扣背包道具后向拍卖行上架商品。
     */
    public Task HandleAuctionSellAsync(PlayerActor playerActor, AuctionSellReq req)
    {
        return _auctionClientManager.HandleAuctionSellAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.AuctionActor）预扣钻石后执行拍卖行竞拍或一口价购买。
     */
    public Task HandleAuctionBidOrBuyAsync(PlayerActor playerActor, AuctionBidOrBuyReq req)
    {
        return _auctionClientManager.HandleAuctionBidOrBuyAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.AuctionActor）取消本人已上架的拍卖单。
     */
    public Task HandleAuctionCancelAsync(PlayerActor playerActor, AuctionCancelReq req)
    {
        return _auctionClientManager.HandleAuctionCancelAsync(playerActor, req);
    }
}
