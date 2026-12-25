using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db.Model;

/// <summary>好友或黑名单关系内嵌文档</summary>
public sealed class FriendRelationDoc
{
    [BsonElement("roleId")] public long RoleId { get; set; }
    [BsonElement("sectorId")] public int SectorId { get; set; }
    [BsonElement("name")] public string Name { get; set; } = string.Empty;
    [BsonElement("profession")] public int Profession { get; set; }
    [BsonElement("level")] public int Level { get; set; } = 1;
    [BsonElement("combatPower")] public long CombatPower { get; set; }
    [BsonElement("intimacy")] public int Intimacy { get; set; }
}
