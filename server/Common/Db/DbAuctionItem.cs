using Common.Db.Model;
using Common.Mongo;
using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db;

/// <summary>拍卖行拍品纯数据文档（由 Center.AuctionActor(sectorId) 独占串行读写）</summary>
public sealed class DbAuctionItem : IDbDocument<long>
{
    public static string CollectionName
    {
        get
        {
            return "AuctionItem";
        }
    }

    public const string FieldSectorId = "sectorId";
    public const string FieldStatus = "status";
    public const string FieldExpireAt = "expireAt";

    public const int StatusActive = 1;
    public const int StatusSold = 2;
    public const int StatusCancelled = 3;
    public const int StatusExpired = 4;

    [BsonId] public long AuctionId { get; set; }
    [BsonElement("sectorId")] public int SectorId { get; set; } = 1;
    [BsonElement("sellerRoleId")] public long SellerRoleId { get; set; }
    [BsonElement("sellerName")] public string SellerName { get; set; } = string.Empty;
    [BsonElement("item")] public ItemDoc Item { get; set; } = new();
    [BsonElement("category")] public int Category { get; set; } = 1;
    [BsonElement("startPrice")] public long StartPrice { get; set; }
    [BsonElement("currentBid")] public long CurrentBid { get; set; }
    [BsonElement("buyoutPrice")] public long BuyoutPrice { get; set; }
    [BsonElement("bidderRoleId")] public long BidderRoleId { get; set; }
    [BsonElement("bidderName")] public string BidderName { get; set; } = string.Empty;
    [BsonElement("status")] public int Status { get; set; } = StatusActive;
    [BsonElement("createdAt")] public long CreatedAt { get; set; }
    [BsonElement("expireAt")] public long ExpireAt { get; set; }

    public long GetId()
    {
        return AuctionId;
    }
}
