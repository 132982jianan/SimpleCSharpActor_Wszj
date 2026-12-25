using Center.Modules.Auction.Actor;
using Center.Modules.Auction.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Auction;

/*
功能：Center 按区服分片的拍卖行对外唯一服务入口，负责向对应区服 AuctionActor 投递消息及承接邮箱回调。
*/
public sealed class AuctionService : IService
{
    private const int FlushIntervalSeconds = 10;

    [Inject] private ActorManager _actorManager = null!;
    [Inject] private AuctionManager _auctionManager = null!;

    private CancellationTokenSource? _flushTimerCancellationSource;

    /*
    功能：（CenterStart -> Center.AuctionService -> Center.AuctionActor）启动周期性拍卖行脏数据批量刷盘定时任务。
    */
    public Task OnAfterInitAsync()
    {
        _flushTimerCancellationSource = new CancellationTokenSource();
        var cancellationToken = _flushTimerCancellationSource.Token;

        _ = Task.Run(async () =>
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(FlushIntervalSeconds), cancellationToken);
                    _actorManager.BroadcastProto<AuctionActorId, AuctionActorState, AuctionFlushAsk>(
                        new AuctionFlushAsk { Force = false });
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }, cancellationToken);
        return Task.CompletedTask;
    }

    /*
    功能：（CenterStart -> Center.AuctionService -> Center.AuctionActor）优雅停服时取消定时任务并强制刷盘排空所有区服 AuctionActor。
    */
    public async Task OnShutdownAsync()
    {
        _flushTimerCancellationSource?.Cancel();
        await _actorManager.FinalizeProtoAsync<AuctionActorId, AuctionActorState, AuctionShutdownAsk>(new AuctionShutdownAsk());
    }

    /*
    功能：（CenterRpcImpl -> Center.AuctionActor）向目标区服 AuctionActor 发起查询拍卖行列表 CallProtoAsync 请求。
    */
    public async Task<CenterAuctionListAnswer> AuctionListAsync(CenterAuctionListAsk listAsk)
    {
        // 1. 归一化区服分片 ID 并投递到对应 AuctionActor 邮箱
        var sectorId = Math.Max(1, listAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<AuctionActorId, AuctionActorState, CenterAuctionListAsk, CenterAuctionListAnswer>(
            new AuctionActorId(sectorId), listAsk);

        // 2. 兜底返回服务繁忙应答或正常结果
        return answer ?? new CenterAuctionListAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "拍卖行服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.AuctionActor）向目标区服 AuctionActor 发起上架拍品 CallProtoAsync 请求。
    */
    public async Task<CenterAuctionSellAnswer> AuctionSellAsync(CenterAuctionSellAsk sellAsk)
    {
        // 1. 归一化区服分片 ID 并投递到对应 AuctionActor 邮箱
        var sectorId = Math.Max(1, sellAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<AuctionActorId, AuctionActorState, CenterAuctionSellAsk, CenterAuctionSellAnswer>(
            new AuctionActorId(sectorId), sellAsk);

        // 2. 兜底返回服务繁忙应答或正常结果
        return answer ?? new CenterAuctionSellAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "拍卖行服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.AuctionActor）向目标区服 AuctionActor 发起竞价或一口价购买 CallProtoAsync 请求。
    */
    public async Task<CenterAuctionBidOrBuyAnswer> AuctionBidOrBuyAsync(CenterAuctionBidOrBuyAsk bidAsk)
    {
        // 1. 归一化区服分片 ID 并投递到对应 AuctionActor 邮箱
        var sectorId = Math.Max(1, bidAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<AuctionActorId, AuctionActorState, CenterAuctionBidOrBuyAsk, CenterAuctionBidOrBuyAnswer>(
            new AuctionActorId(sectorId), bidAsk);

        // 2. 兜底返回服务繁忙应答或正常结果
        return answer ?? new CenterAuctionBidOrBuyAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "拍卖行服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.AuctionActor）向目标区服 AuctionActor 发起拍品下架 CallProtoAsync 请求。
    */
    public async Task<CenterAuctionCancelAnswer> AuctionCancelAsync(CenterAuctionCancelAsk cancelAsk)
    {
        // 1. 归一化区服分片 ID 并投递到对应 AuctionActor 邮箱
        var sectorId = Math.Max(1, cancelAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<AuctionActorId, AuctionActorState, CenterAuctionCancelAsk, CenterAuctionCancelAnswer>(
            new AuctionActorId(sectorId), cancelAsk);

        // 2. 兜底返回服务繁忙应答或正常结果
        return answer ?? new CenterAuctionCancelAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "拍卖行服务繁忙" };
    }

    /*
    功能：（Center.AuctionActor 邮箱内）受理拍卖行列表查询消息，委托 AuctionManager 串行读取分区拍品。
    */
    public Task<CenterAuctionListAnswer> HandleAuctionListAsync(AuctionActor actor, CenterAuctionListAsk listAsk)
    {
        return _auctionManager.HandleAuctionListAsync(actor, listAsk);
    }

    /*
    功能：（Center.AuctionActor 邮箱内）受理拍品上架消息，委托 AuctionManager 串行落库并登记在售拍品。
    */
    public Task<CenterAuctionSellAnswer> HandleAuctionSellAsync(AuctionActor actor, CenterAuctionSellAsk sellAsk)
    {
        return _auctionManager.HandleAuctionSellAsync(actor, sellAsk);
    }

    /*
    功能：（Center.AuctionActor 邮箱内）受理竞价或一口价购买消息，委托 AuctionManager 执行串行撮合与清算。
    */
    public Task<CenterAuctionBidOrBuyAnswer> HandleAuctionBidOrBuyAsync(AuctionActor actor, CenterAuctionBidOrBuyAsk bidAsk)
    {
        return _auctionManager.HandleAuctionBidOrBuyAsync(actor, bidAsk);
    }

    /*
    功能：（Center.AuctionActor 邮箱内）受理拍品下架消息，委托 AuctionManager 执行串行撤单与物品退回。
    */
    public Task<CenterAuctionCancelAnswer> HandleAuctionCancelAsync(AuctionActor actor, CenterAuctionCancelAsk cancelAsk)
    {
        return _auctionManager.HandleAuctionCancelAsync(actor, cancelAsk);
    }

    /*
    功能：（Center.AuctionActor 邮箱内）受理周期刷盘消息，委托 AuctionManager 批量落库脏拍品。
    */
    public Task<AuctionFlushAnswer> HandleAuctionFlushAsync(AuctionActor auctionActor, AuctionFlushAsk auctionFlushAsk)
    {
        return _auctionManager.HandleAuctionFlushAsync(auctionActor, auctionFlushAsk);
    }

    /*
    功能：（Center.AuctionActor 邮箱内）受理优雅停服消息，委托 AuctionManager 强制落库后关闭 Actor。
    */
    public Task<AuctionShutdownAnswer> HandleAuctionShutdownAsync(AuctionActor auctionActor, AuctionShutdownAsk auctionShutdownAsk)
    {
        return _auctionManager.HandleAuctionShutdownAsync(auctionActor, auctionShutdownAsk);
    }
}
