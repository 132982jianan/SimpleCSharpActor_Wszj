using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db.Model;

/// <summary>公会成员纯数据内嵌文档</summary>
public sealed class GuildMemberDoc
{
    [BsonElement("roleId")] public long RoleId { get; set; }
    [BsonElement("name")] public string Name { get; set; } = string.Empty;
    [BsonElement("profession")] public int Profession { get; set; }
    [BsonElement("level")] public int Level { get; set; } = 1;
    [BsonElement("combatPower")] public long CombatPower { get; set; }
    [BsonElement("position")] public int Position { get; set; } = 1;
    [BsonElement("totalDonate")] public long TotalDonate { get; set; }
    [BsonElement("joinedAt")] public long JoinedAt { get; set; }
}
