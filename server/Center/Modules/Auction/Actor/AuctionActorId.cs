using Common.Actor;

namespace Center.Modules.Auction.Actor;

/// <summary>按 SectorId 分片的拍卖行 ActorId（单区严格串行无锁防超卖与双花）</summary>
public readonly record struct AuctionActorId(int SectorId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "AuctionActor";
        }
    }

    public override string ToString()
    {
        return SectorId.ToString();
    }
}
