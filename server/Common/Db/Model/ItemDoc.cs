using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db.Model;

/// <summary>道具实例纯数据内嵌文档</summary>
public sealed class ItemDoc
{
    [BsonElement("uid")] public long Uid { get; set; }
    [BsonElement("itemId")] public int ItemId { get; set; }
    [BsonElement("count")] public int Count { get; set; }
    [BsonElement("bound")] public bool Bound { get; set; }
    [BsonElement("bagSlot")] public int BagSlot { get; set; }
    [BsonElement("quality")] public int Quality { get; set; } = 1;
    [BsonElement("score")] public int Score { get; set; }
    [BsonElement("refineLevel")] public int RefineLevel { get; set; }
}
