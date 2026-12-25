using Common.Db.Model;
using Common.Mongo;
using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db;

/// <summary>公会集合文档（由 Center.GuildActor 独占串行读写，按 SectorId 逻辑隔离区服）</summary>
public sealed class DbGuild : IDbDocument<long>
{
    public static string CollectionName
    {
        get
        {
            return "Guild";
        }
    }

    public const string FieldSectorId = "sectorId";
    public const string FieldName = "name";
    public const string FieldLevel = "level";

    [BsonId] public long GuildId { get; set; }
    [BsonElement("sectorId")] public int SectorId { get; set; } = 1;
    [BsonElement("name")] public string Name { get; set; } = string.Empty;
    [BsonElement("level")] public int Level { get; set; } = 1;
    [BsonElement("fund")] public long Fund { get; set; }
    [BsonElement("leaderRoleId")] public long LeaderRoleId { get; set; }
    [BsonElement("leaderName")] public string LeaderName { get; set; } = string.Empty;
    [BsonElement("notice")] public string Notice { get; set; } = "欢迎加入公会！";
    [BsonElement("members")] public List<GuildMemberDoc> Members { get; set; } = new();
    [BsonElement("applicants")] public List<GuildMemberDoc> Applicants { get; set; } = new();
    [BsonElement("techs")] public Dictionary<string, int> Techs { get; set; } = new();
    [BsonElement("createdAt")] public long CreatedAt { get; set; }

    public long GetId()
    {
        return GuildId;
    }
}
