using Common.Db;
using Common.Db.Model;
using Proto;

namespace Center.Modules.Auction.Manager;

/*
功能：Center 拍卖行下行 Protobuf 协议组装与持久化文档转换管理器，供 AuctionManager 调用。
*/
public sealed class AuctionProtoManager
{
    /*
    功能：（Center.AuctionActor 邮箱内）将 MongoDB 物品子文档转换为下行 ItemData Protobuf 结构。
    */
    public ItemData BuildItemProto(ItemDoc itemDoc)
    {
        return new ItemData
        {
            Uid = itemDoc.Uid,
            ItemId = itemDoc.ItemId,
            Count = itemDoc.Count,
            Bound = itemDoc.Bound,
            BagSlot = itemDoc.BagSlot,
            Quality = itemDoc.Quality,
            Score = itemDoc.Score,
            RefineLevel = itemDoc.RefineLevel
        };
    }

    /*
    功能：（Center.AuctionActor 邮箱内）将上行 ItemData 快照转换为可持久化的 MongoDB ItemDoc 文档。
    */
    public ItemDoc BuildItemDoc(ItemData itemData)
    {
        return new ItemDoc
        {
            Uid = itemData.Uid,
            ItemId = itemData.ItemId,
            Count = itemData.Count,
            Bound = itemData.Bound,
            BagSlot = itemData.BagSlot,
            Quality = itemData.Quality,
            Score = itemData.Score,
            RefineLevel = itemData.RefineLevel
        };
    }

    /*
    功能：（Center.AuctionActor 邮箱内）将拍品持久化文档组装为下行 AuctionItemEntry Protobuf 条目。
    */
    public AuctionItemEntry BuildAuctionItemEntry(DbAuctionItem dbAuctionItem)
    {
        return new AuctionItemEntry
        {
            AuctionId = dbAuctionItem.AuctionId,
            SectorId = dbAuctionItem.SectorId,
            SellerRoleId = dbAuctionItem.SellerRoleId,
            SellerName = dbAuctionItem.SellerName,
            Item = BuildItemProto(dbAuctionItem.Item),
            Category = dbAuctionItem.Category,
            StartPrice = dbAuctionItem.StartPrice,
            CurrentBid = dbAuctionItem.CurrentBid,
            BuyoutPrice = dbAuctionItem.BuyoutPrice,
            BidderRoleId = dbAuctionItem.BidderRoleId,
            ExpireAt = dbAuctionItem.ExpireAt
        };
    }
}
