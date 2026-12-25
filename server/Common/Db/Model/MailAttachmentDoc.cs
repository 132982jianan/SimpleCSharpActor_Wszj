using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db.Model;

/// <summary>邮件附件纯数据内嵌文档（ItemId 负值代表货币类型，正值代表道具配置 ID）</summary>
public sealed class MailAttachmentDoc
{
    [BsonElement("itemId")] public int ItemId { get; set; }
    [BsonElement("count")] public long Count { get; set; }
}
