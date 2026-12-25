using YamlDotNet.Serialization;

namespace Common.Config;

/// <summary>Redis 连接配置</summary>
public sealed class RedisConfig
{
    [YamlMember(Alias = "host")] public string Host { get; set; } = "redis";
    [YamlMember(Alias = "port")] public int Port { get; set; } = 36379;
    [YamlMember(Alias = "password")] public string Password { get; set; } = "redis_password";
    [YamlMember(Alias = "database")] public int Database { get; set; } = 0;

    public RedisConfig ApplyEnvOverrides()
    {
        if (Environment.GetEnvironmentVariable("REDIS_HOST") is { Length: > 0 } redisHost)
        {
            Host = redisHost;
        }
        if (int.TryParse(Environment.GetEnvironmentVariable("REDIS_PORT"), out var redisPort))
        {
            Port = redisPort;
        }
        if (Environment.GetEnvironmentVariable("REDIS_PASSWORD") is { Length: > 0 } redisPassword)
        {
            Password = redisPassword;
        }
        if (int.TryParse(Environment.GetEnvironmentVariable("REDIS_DB"), out var redisDatabase))
        {
            Database = redisDatabase;
        }
        return this;
    }
}
