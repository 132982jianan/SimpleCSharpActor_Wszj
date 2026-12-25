using Common.Mongo;
using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db;

/// <summary>原子发号序列类型</summary>
public enum SeqType
{
    Role,
    Guild,
    AuctionItem,
    Mail,
    ItemUid,
    Team,
    MapInstance
}

public static class SeqTypeExtensions
{
    public static string Key(this SeqType seqType)
    {
        return seqType switch
        {
            SeqType.Role => "Role",
            SeqType.Guild => "Guild",
            SeqType.AuctionItem => "AuctionItem",
            SeqType.Mail => "Mail",
            SeqType.ItemUid => "ItemUid",
            SeqType.Team => "Team",
            SeqType.MapInstance => "MapInstance",
            _ => throw new ArgumentOutOfRangeException(nameof(seqType), seqType, null)
        };
    }

    public static string FieldPath(this SeqType seqType)
    {
        return $"seq.{seqType.Key()}";
    }
}

/// <summary>全服全局元数据与原子发号序列集合文档（_id 固定为 1）</summary>
public sealed class DbGlobal : IDbDocument<int>
{
    public const int FixedId = 1;

    public static string CollectionName
    {
        get
        {
            return "Global";
        }
    }

    [BsonId] public int Id { get; set; } = FixedId;
    [BsonElement("code")] public int Code { get; set; }
    [BsonElement("firstOpenAt")] public DateTime FirstOpenAt { get; set; }
    [BsonElement("seq")] public Dictionary<string, long> Seq { get; set; } = new();

    public int GetId()
    {
        return Id;
    }
}
