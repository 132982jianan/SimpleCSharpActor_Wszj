using Common.Mongo;
using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db;

/// <summary>单角色好友、申请与黑名单纯关系文档（仅存自身好友亲密度映射与申请/黑名单 Set，展示摘要由 CenterPlayerInfoService 并发缓存提供）</summary>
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
    [BsonElement("requests")] public HashSet<long> Requests { get; set; } = new();
    [BsonElement("sentRequests")] public HashSet<long> SentRequests { get; set; } = new();
    [BsonElement("blacklist")] public HashSet<long> Blacklist { get; set; } = new();

    public long GetId()
    {
        return RoleId;
    }
}
