using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db.Model;

/// <summary>装备槽位纯数据内嵌文档（强化与宝石槽随部位继承）</summary>
public sealed class EquipSlotDoc
{
    [BsonElement("slot")] public int Slot { get; set; }
    [BsonElement("equip")] public ItemDoc? Equip { get; set; }
    [BsonElement("enhanceLevel")] public int EnhanceLevel { get; set; }
    [BsonElement("gemIds")] public List<int> GemIds { get; set; } = new() { 0, 0, 0 };
}
