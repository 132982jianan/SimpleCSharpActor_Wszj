using Common.Mongo;
using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db;

/// <summary>跨节点原子登录占位与切服交接账号集合文档</summary>
public sealed class DbAccount : IDbDocument<string>
{
    public static string CollectionName
    {
        get
        {
            return "Account";
        }
    }

    public const string FieldId = "_id";
    public const string FieldLoginName = "loginName";
    public const string FieldGameNodeId = "gameNodeId";
    public const string FieldLoginAt = "loginAt";
    public const string FieldTransferState = "transferState";
    public const string FieldTargetNodeId = "targetNodeId";
    public const string FieldTransferEpoch = "transferEpoch";
    public const string FieldTransferExpireAt = "transferExpireAt";

    public const int TransferStateNone = 0;
    public const int TransferStateTransferring = 1;

    [BsonId] public string AccountId { get; set; } = string.Empty;
    [BsonElement("loginName")] public string LoginName { get; set; } = string.Empty;
    [BsonElement("gameNodeId")] public int? GameNodeId { get; set; }
    [BsonElement("loginAt")] public DateTime? LoginAt { get; set; }
    [BsonElement("transferState")] public int TransferState { get; set; } = TransferStateNone;
    [BsonElement("targetNodeId")] public int? TargetNodeId { get; set; }
    [BsonElement("transferEpoch")] public long TransferEpoch { get; set; }
    [BsonElement("transferExpireAt")] public DateTime? TransferExpireAt { get; set; }
    [BsonElement("lastSectorId")] public int LastSectorId { get; set; } = 1;
    [BsonElement("lastRoleId")] public long LastRoleId { get; set; }
    [BsonElement("createdAt")] public DateTime? CreatedAt { get; set; }

    public string GetId()
    {
        return AccountId;
    }
}
