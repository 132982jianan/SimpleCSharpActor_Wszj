using Common.Actor;

namespace Center.Modules.Auction.Actor;

/// <summary>单区服拍卖行 Actor</summary>
public sealed class AuctionActor : Actor<AuctionActorId, AuctionActorState>
{
    public AuctionActor(AuctionActorId actorId, AuctionActorState? actorState) : base(actorId, actorState)
    {
    }
}
