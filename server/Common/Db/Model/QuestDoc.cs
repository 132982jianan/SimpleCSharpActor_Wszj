using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db.Model;

/// <summary>任务进度纯数据内嵌文档</summary>
public sealed class QuestDoc
{
    [BsonElement("questId")] public int QuestId { get; set; }
    [BsonElement("progress")] public int Progress { get; set; }
    [BsonElement("state")] public int State { get; set; } = 1;
}
