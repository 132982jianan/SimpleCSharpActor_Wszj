using Center.Modules.Auction;
using Center.Modules.Auction.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>AuctionActor 邮箱消息绑定器（按 SectorId 分片隔离，单一职责：一个拍卖操作对应一对独立命令）</summary>
public sealed class AuctionActorHandler : IActorHandler
{
    [Inject] private AuctionService _auctionService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<AuctionActor, AuctionActorId, AuctionActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.AuctionActor）检索本区服当前在售拍品列表。
        actorGroup.ProtoRequestSpawn<CenterAuctionListAsk, CenterAuctionListAnswer>((actor, listAsk, _) => _auctionService.HandleAuctionListAsync(actor, listAsk));

        //功能：（Game.PlayerActor -> Center.AuctionActor）串行上架拍品并落库。
        actorGroup.ProtoRequestSpawn<CenterAuctionSellAsk, CenterAuctionSellAnswer>((actor, sellAsk, _) => _auctionService.HandleAuctionSellAsync(actor, sellAsk));

        //功能：（Game.PlayerActor -> Center.AuctionActor）串行处理拍品竞价或一口价直购与邮件清算。
        actorGroup.ProtoRequestSpawn<CenterAuctionBidOrBuyAsk, CenterAuctionBidOrBuyAnswer>((actor, bidAsk, _) => _auctionService.HandleAuctionBidOrBuyAsync(actor, bidAsk));

        //功能：（Game.PlayerActor -> Center.AuctionActor）卖家下架未出价拍品并通过邮件退回。
        actorGroup.ProtoRequestSpawn<CenterAuctionCancelAsk, CenterAuctionCancelAnswer>((actor, cancelAsk, _) => _auctionService.HandleAuctionCancelAsync(actor, cancelAsk));

        /*******************非玩家请求*******************/

        //功能：（Center.AuctionService 定时任务 -> Center.AuctionActor）将脏拍品文档批量异步刷盘。
        actorGroup.ProtoRequest<AuctionFlushAsk, AuctionFlushAnswer>(_auctionService.HandleAuctionFlushAsync);

        //功能：（Center.AuctionService 优雅停服 -> Center.AuctionActor）强制刷盘全部脏拍品并关闭 Actor。
        actorGroup.ProtoRequest<AuctionShutdownAsk, AuctionShutdownAnswer>(_auctionService.HandleAuctionShutdownAsync);
    }
}
