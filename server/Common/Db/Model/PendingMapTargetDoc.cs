using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db.Model;

/// <summary>单 MongoDB 极简直连切服待进目标地图标识</summary>
public sealed class PendingMapTargetDoc
{
    [BsonElement("targetNodeId")] public int TargetNodeId { get; set; }
    [BsonElement("targetMapId")] public int TargetMapId { get; set; }
    [BsonElement("targetMapInstanceId")] public long TargetMapInstanceId { get; set; }
    [BsonElement("targetLineId")] public int TargetLineId { get; set; }
    [BsonElement("spawnX")] public float SpawnX { get; set; }
    [BsonElement("spawnY")] public float SpawnY { get; set; }
    [BsonElement("spawnZ")] public float SpawnZ { get; set; }
    [BsonElement("isReturnHome")] public bool IsReturnHome { get; set; }
}
