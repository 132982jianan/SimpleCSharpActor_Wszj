using Common.Mongo;
using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db;

/// <summary>世界 Boss 全局刷新与击杀记录集合文档</summary>
public sealed class DbWorldBoss : IDbDocument<string>
{
    public static string CollectionName
    {
        get
        {
            return "WorldBoss";
        }
    }

    [BsonId] public string BossKey { get; set; } = string.Empty;
    [BsonElement("bossId")] public int BossId { get; set; }
    [BsonElement("sectorId")] public int SectorId { get; set; }
    [BsonElement("alive")] public bool Alive { get; set; } = true;
    [BsonElement("nextRespawnAt")] public long NextRespawnAt { get; set; }
    [BsonElement("lastKillerName")] public string LastKillerName { get; set; } = string.Empty;

    public string GetId()
    {
        return BossKey;
    }
}
