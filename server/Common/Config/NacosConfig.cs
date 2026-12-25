using YamlDotNet.Serialization;

namespace Common.Config;

/// <summary>Nacos/rnacos 连接配置（本地读取，支持环境变量覆盖）</summary>
public sealed class NacosConfig
{
    [YamlMember(Alias = "host")] public string Host { get; set; } = "rnacos";
    [YamlMember(Alias = "port")] public int Port { get; set; } = 8848;
    [YamlMember(Alias = "namespace")] public string Namespace { get; set; } = "public";
    [YamlMember(Alias = "group")] public string Group { get; set; } = "DEFAULT_GROUP";
    [YamlMember(Alias = "username")] public string Username { get; set; } = "nacos";
    [YamlMember(Alias = "password")] public string Password { get; set; } = "nacos123";

    public int GrpcPort
    {
        get
        {
            return Port + 1000;
        }
    }

    public string ServerAddr
    {
        get
        {
            return $"{Host}:{Port}";
        }
    }

    public NacosConfig ApplyEnvOverrides()
    {
        if (Environment.GetEnvironmentVariable("NACOS_HOST") is { Length: > 0 } nacosHost)
        {
            Host = nacosHost;
        }
        if (int.TryParse(Environment.GetEnvironmentVariable("NACOS_PORT"), out var nacosPort))
        {
            Port = nacosPort;
        }
        if (Environment.GetEnvironmentVariable("NACOS_NAMESPACE") is { Length: > 0 } nacosNamespace)
        {
            Namespace = nacosNamespace;
        }
        if (Environment.GetEnvironmentVariable("NACOS_GROUP") is { Length: > 0 } nacosGroup)
        {
            Group = nacosGroup;
        }
        if (Environment.GetEnvironmentVariable("NACOS_USERNAME") is { Length: > 0 } nacosUsername)
        {
            Username = nacosUsername;
        }
        if (Environment.GetEnvironmentVariable("NACOS_PASSWORD") is { Length: > 0 } nacosPassword)
        {
            Password = nacosPassword;
        }
        return this;
    }
}
