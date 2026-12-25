using Common.Actor;
using Common.Db;

namespace Center.Modules.Auction.Actor;

/// <summary>单区服拍卖行独占内存状态（支持脏拍品异步批量刷盘）</summary>
public sealed class AuctionActorState : IActorState
{
    public bool LoadedFromDb { get; set; }
    public Dictionary<long, DbAuctionItem> ActiveItems { get; } = new();
    public Dictionary<long, DbAuctionItem> DirtyAuctionItems { get; } = new();
}
