using System.Net.Sockets;
using Common.Config;
using Common.Context;
using Microsoft.Extensions.DependencyInjection;
using Nacos.V2;
using Nacos.V2.DependencyInjection;
using Nacos.V2.Naming.Dtos;
using Serilog;

namespace Common.Nacos;

/// <summary>rnacos v2 gRPC 客户端门面（基于官方 nacos-sdk-csharp，提供服务注册发现与配置管理）</summary>
public sealed class NacosClient : IAsyncDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly NacosConfig _config;

    public INacosNamingService Naming { get; }
    public INacosConfigService ConfigService { get; }
    public string ServerAddress
    {
        get
        {
            return $"http://{_config.Host}:{_config.Port}";
        }
    }
    public string Group
    {
        get
        {
            return _config.Group;
        }
    }

    private static NacosClient? _global;
    public static NacosClient Global
    {
        get
        {
            return _global ?? throw new InvalidOperationException("NacosClient 尚未初始化");
        }
    }

    public static NacosClient? TryGlobal
    {
        get
        {
            return _global;
        }
    }

    private NacosClient(ServiceProvider serviceProvider, NacosConfig nacosConfig, INacosNamingService namingService, INacosConfigService configService)
    {
        _serviceProvider = serviceProvider;
        _config = nacosConfig;
        Naming = namingService;
        ConfigService = configService;
    }

    /// <summary>等待 rnacos HTTP(:8848)/gRPC(:9848) 端口可达并初始化 nacos-sdk-csharp 客户端</summary>
    public static async Task<NacosClient> InitAsync()
    {
        var nacosConfig = ConfigLoader.LoadNacosConfig();

        while (true)
        {
            var httpReachable = await IsPortReachableAsync(nacosConfig.Host, nacosConfig.Port);
            var grpcReachable = await IsPortReachableAsync(nacosConfig.Host, nacosConfig.GrpcPort);
            if (httpReachable && grpcReachable)
            {
                break;
            }

            Serilog.Log.Warning("等待 rnacos 可达 (http={Host}:{Port} ok={HttpOk}, grpc={Host}:{GrpcPort} ok={GrpcOk})，5 秒后重试...",
                nacosConfig.Host, nacosConfig.Port, httpReachable, nacosConfig.Host, nacosConfig.GrpcPort, grpcReachable);
            await Task.Delay(TimeSpan.FromSeconds(5));
        }

        var nacosNamespace = string.Equals(nacosConfig.Namespace, "public", StringComparison.OrdinalIgnoreCase) ? "" : nacosConfig.Namespace;
        var serverUrl = $"http://{nacosConfig.Host}:{nacosConfig.Port}";

        void ConfigureOptions(NacosSdkOptions nacosOptions)
        {
            nacosOptions.ServerAddresses = [serverUrl];
            nacosOptions.Namespace = nacosNamespace;
            nacosOptions.DefaultTimeOut = 15000;
            nacosOptions.UserName = nacosConfig.Username;
            nacosOptions.Password = nacosConfig.Password;
            nacosOptions.ConfigUseRpc = true;
            nacosOptions.NamingUseRpc = true;
            nacosOptions.NamingLoadCacheAtStart = "false";
        }

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection.AddNacosV2Naming(ConfigureOptions);
        serviceCollection.AddNacosV2Config(ConfigureOptions);
        var serviceProvider = serviceCollection.BuildServiceProvider();

        var namingService = serviceProvider.GetRequiredService<INacosNamingService>();
        var configService = serviceProvider.GetRequiredService<INacosConfigService>();

        var nacosClient = new NacosClient(serviceProvider, nacosConfig, namingService, configService);
        _global = nacosClient;
        Serilog.Log.Information("NacosClient 初始化完成: server={Server}, group={Group}", serverUrl, nacosConfig.Group);
        return nacosClient;
    }

    private static async Task<bool> IsPortReachableAsync(string host, int port)
    {
        try
        {
            using var tcpClient = new TcpClient();
            using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await tcpClient.ConnectAsync(host, port, cancellationTokenSource.Token);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<string?> GetConfigAsync(string dataId)
    {
        try
        {
            var content = await ConfigService.GetConfig(dataId, _config.Group, 5000);
            return string.IsNullOrWhiteSpace(content) ? null : content;
        }
        catch
        {
            return null;
        }
    }

    public async Task PublishConfigAsync(string dataId, string content)
    {
        try
        {
            await ConfigService.PublishConfig(dataId, _config.Group, content, "yaml");
        }
        catch (Exception exception)
        {
            Serilog.Log.Warning(exception, "发布默认配置 {DataId} 到 Nacos 失败（可忽略）", dataId);
        }
    }

    private static Instance BuildCurrentInstance()
    {
        var selfNodeInfo = NodeContext.SelfNodeInfo;
        return new Instance
        {
            Ip = selfNodeInfo.PrivateIp,
            Port = selfNodeInfo.PrivateRpcPort,
            Weight = 1.0,
            Healthy = true,
            Enabled = true,
            Ephemeral = true,
            ClusterName = "DEFAULT",
            ServiceName = selfNodeInfo.Kind.ServiceName(),
            Metadata = selfNodeInfo.ToNacosMetadata()
        };
    }

    public async Task RegisterCurrentNodeAsync()
    {
        var selfNodeInfo = NodeContext.SelfNodeInfo;
        var serviceInstance = BuildCurrentInstance();
        await Naming.RegisterInstance(selfNodeInfo.Kind.ServiceName(), _config.Group, serviceInstance);
        Serilog.Log.Information("已向 rnacos 注册当前节点: {Process} ({Ip}:{Port})", selfNodeInfo.ProcessName, selfNodeInfo.PrivateIp, selfNodeInfo.PrivateRpcPort);
    }

    public async Task DeregisterCurrentNodeAsync()
    {
        var selfNodeInfo = NodeContext.TrySelfNodeInfo;
        if (selfNodeInfo is null)
        {
            return;
        }
        try
        {
            var serviceInstance = BuildCurrentInstance();
            await Naming.DeregisterInstance(selfNodeInfo.Kind.ServiceName(), _config.Group, serviceInstance);
            Serilog.Log.Information("已从 rnacos 摘除节点注册: {Process}", selfNodeInfo.ProcessName);
        }
        catch (Exception exception)
        {
            Serilog.Log.Warning(exception, "摘除 rnacos 节点注册失败");
        }
    }

    public async Task<List<Instance>> GetInstancesAsync(NodeKind nodeKind)
    {
        var serviceInstances = await Naming.GetAllInstances(nodeKind.ServiceName(), _config.Group, false);
        return serviceInstances ?? new List<Instance>();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await Naming.ShutDown();
        }
        catch
        {
        }
        try
        {
            await ConfigService.ShutDown();
        }
        catch
        {
        }
        await _serviceProvider.DisposeAsync();
    }
}
