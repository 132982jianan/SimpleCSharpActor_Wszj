using System.Reflection;
using Common.Nacos;
using Serilog;
using YamlDotNet.Serialization;

namespace Common.Config;

/// <summary>分层配置加载器（优先级：Env > Nacos > ../conf/ > conf/ > EmbeddedResource 内置兜底）</summary>
public static class ConfigLoader
{
    private static readonly IDeserializer YamlDeserializer = new DeserializerBuilder()
        .IgnoreUnmatchedProperties()
        .Build();

    private static string? TryReadLocalConf(string fileName)
    {
        string[] candidatePaths =
        [
            Path.Combine(AppContext.BaseDirectory, "..", "conf", fileName),
            Path.Combine(AppContext.BaseDirectory, "conf", fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "conf", fileName)
        ];

        foreach (var candidatePath in candidatePaths)
        {
            if (File.Exists(candidatePath))
            {
                return File.ReadAllText(candidatePath);
            }
        }
        return null;
    }

    private static string ReadEmbeddedConf(string fileName)
    {
        var executingAssembly = Assembly.GetExecutingAssembly();
        var resourceName = $"Common.Resources.conf.{fileName}";
        using var resourceStream = executingAssembly.GetManifestResourceStream(resourceName)
            ?? throw new FileNotFoundException($"未找到内置默认配置资源: {resourceName}");
        using var streamReader = new StreamReader(resourceStream);
        return streamReader.ReadToEnd();
    }

    public static string ReadEmbeddedConfigJson(string fileName)
    {
        var executingAssembly = Assembly.GetExecutingAssembly();
        var resourceName = $"Common.Resources.config.json.{fileName}";
        using var resourceStream = executingAssembly.GetManifestResourceStream(resourceName)
            ?? throw new FileNotFoundException($"未找到内置策划配置资源: {resourceName}");
        using var streamReader = new StreamReader(resourceStream);
        return streamReader.ReadToEnd();
    }

    public static NacosConfig LoadNacosConfig()
    {
        var yamlContent = TryReadLocalConf("nacos.yml") ?? ReadEmbeddedConf("nacos.yml");
        var nacosConfig = YamlDeserializer.Deserialize<NacosConfig>(yamlContent) ?? new NacosConfig();
        return nacosConfig.ApplyEnvOverrides();
    }

    private static async Task<T> LoadSharedYamlAsync<T>(string fileName) where T : class, new()
    {
        var nacosClient = NacosClient.TryGlobal;
        string? yamlContent = null;
        if (nacosClient is not null)
        {
            yamlContent = await nacosClient.GetConfigAsync(fileName);
        }

        if (string.IsNullOrWhiteSpace(yamlContent))
        {
            yamlContent = TryReadLocalConf(fileName) ?? ReadEmbeddedConf(fileName);
            if (nacosClient is not null)
            {
                await nacosClient.PublishConfigAsync(fileName, yamlContent);
            }
            Serilog.Log.Information("配置 {File} 使用本地/内置模板加载", fileName);
        }
        else
        {
            Serilog.Log.Information("配置 {File} 从 Nacos 加载成功", fileName);
        }

        return YamlDeserializer.Deserialize<T>(yamlContent) ?? new T();
    }

    public static Task<NetConfig> LoadNetConfigAsync()
    {
        return LoadSharedYamlAsync<NetConfig>("net.yml");
    }

    public static async Task<MongoConfig> LoadMongoConfigAsync()
    {
        var mongoConfig = await LoadSharedYamlAsync<MongoConfig>("mongo.yml");
        return mongoConfig.ApplyEnvOverrides();
    }

    public static async Task<RedisConfig> LoadRedisConfigAsync()
    {
        var redisConfig = await LoadSharedYamlAsync<RedisConfig>("redis.yml");
        return redisConfig.ApplyEnvOverrides();
    }
}
