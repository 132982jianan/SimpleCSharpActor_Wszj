using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db.Model;

/// <summary>公会成员纯业务内嵌文档（展示摘要由 CenterPlayerInfoService 并发缓存提供）</summary>
public sealed class GuildMemberDoc
{
    [BsonElement("roleId")] public long RoleId { get; set; }
    [BsonElement("position")] public int Position { get; set; } = 1;
    [BsonElement("totalDonate")] public long TotalDonate { get; set; }
    [BsonElement("joinedAt")] public long JoinedAt { get; set; }
}
