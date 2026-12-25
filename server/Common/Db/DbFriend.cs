using Common.Mongo;
using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db;

/// <summary>角色好友、申请与黑名单纯关系文档（仅存 RoleId 与亲密度，展示摘要由 CenterPlayerMgrService 并发缓存提供）</summary>
public sealed class DbFriend : IDbDocument<long>
{
    public static string CollectionName
    {
        get
        {
            return "Friend";
        }
    }

    [BsonId] public long RoleId { get; set; }
    [BsonElement("friends")] public Dictionary<string, int> Friends { get; set; } = new();
    [BsonElement("requests")] public List<long> Requests { get; set; } = new();
    [BsonElement("blacklist")] public List<long> Blacklist { get; set; } = new();

    public long GetId()
    {
        return RoleId;
    }
}
