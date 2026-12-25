using YamlDotNet.Serialization;

namespace Common.Config;

/// <summary>MongoDB 连接配置</summary>
public sealed class MongoConfig
{
    [YamlMember(Alias = "uri")] public string Uri { get; set; } = "mongodb://mongodb:37017";
    [YamlMember(Alias = "database")] public string Database { get; set; } = "simple_csharp_actor";

    public MongoConfig ApplyEnvOverrides()
    {
        if (Environment.GetEnvironmentVariable("MONGO_URI") is { Length: > 0 } mongoUri)
        {
            Uri = mongoUri;
        }
        if (Environment.GetEnvironmentVariable("MONGO_DATABASE") is { Length: > 0 } mongoDatabase)
        {
            Database = mongoDatabase;
        }
        return this;
    }
}
