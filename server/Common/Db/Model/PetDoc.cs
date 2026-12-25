using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db.Model;

/// <summary>宠物纯数据内嵌文档</summary>
public sealed class PetDoc
{
    [BsonElement("petId")] public int PetId { get; set; }
    [BsonElement("level")] public int Level { get; set; } = 1;
    [BsonElement("star")] public int Star { get; set; } = 1;
    [BsonElement("deployed")] public bool Deployed { get; set; }
}
