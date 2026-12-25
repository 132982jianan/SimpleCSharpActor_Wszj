using Common.Db.Model;
using Common.Mongo;
using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db;

/// <summary>角色好友、申请与黑名单文档</summary>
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
    [BsonElement("friends")] public List<FriendRelationDoc> Friends { get; set; } = new();
    [BsonElement("requests")] public List<FriendRelationDoc> Requests { get; set; } = new();
    [BsonElement("blacklist")] public List<FriendRelationDoc> Blacklist { get; set; } = new();

    public long GetId()
    {
        return RoleId;
    }
}
