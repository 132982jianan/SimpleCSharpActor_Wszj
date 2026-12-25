using Common.Db.Model;
using Common.Mongo;
using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db;

/// <summary>个人与全服邮件纯数据文档</summary>
public sealed class DbMail : IDbDocument<long>
{
    public static string CollectionName
    {
        get
        {
            return "Mail";
        }
    }

    public const string FieldReceiverRoleId = "receiverRoleId";
    public const string FieldExpireAt = "expireAt";

    [BsonId] public long MailId { get; set; }
    [BsonElement("receiverRoleId")] public long ReceiverRoleId { get; set; }
    [BsonElement("sectorId")] public int SectorId { get; set; }
    [BsonElement("title")] public string Title { get; set; } = string.Empty;
    [BsonElement("content")] public string Content { get; set; } = string.Empty;
    [BsonElement("senderName")] public string SenderName { get; set; } = "系统邮件";
    [BsonElement("sendTime")] public long SendTime { get; set; }
    [BsonElement("expireAt")] public long ExpireAt { get; set; }
    [BsonElement("read")] public bool Read { get; set; }
    [BsonElement("claimed")] public bool Claimed { get; set; }
    [BsonElement("attachments")] public List<MailAttachmentDoc> Attachments { get; set; } = new();

    public long GetId()
    {
        return MailId;
    }
}
