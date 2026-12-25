using Common.Actor;
using Common.Db;

namespace Center.Modules.Auction.Actor;

/// <summary>单区服拍卖行独占内存状态（由 EnsureAuctionStateAsync 首次加载初始化）</summary>
public sealed class AuctionActorState : IActorState
{
    public Dictionary<long, DbAuctionItem> ActiveItems { get; } = new();
}
