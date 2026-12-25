using Common.Context;
using Common.Di;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Serilog;

namespace Common.Rpc;

/// <summary>节点内部 gRPC 服务端基座（Kestrel 明文 HTTP/2、就绪闸门、自动挂载 DaemonRpc/健康检查/Reflection）</summary>
public sealed class RpcServer : IAsyncDisposable
{
    private WebApplication? _app;
    private int _ready;

    public bool IsReady
    {
        get
        {
            return Volatile.Read(ref _ready) != 0;
        }
    }

    public void MarkReady()
    {
        Interlocked.Exchange(ref _ready, 1);
        Serilog.Log.Information("RpcServer 已开启就绪闸门，正式对外提供业务 RPC 服务");
    }

    public async Task StartAsync(Action<IServiceCollection>? configureServices = null, Action<IEndpointRouteBuilder>? mapServices = null)
    {
        var listenPort = NodeContext.SelfNodeInfo.PrivateRpcPort;
        var webAppBuilder = WebApplication.CreateSlimBuilder();
        webAppBuilder.Logging.ClearProviders();

        webAppBuilder.WebHost.ConfigureKestrel(kestrelOptions =>
        {
            kestrelOptions.ListenAnyIP(listenPort, listenOptions =>
            {
                listenOptions.Protocols = HttpProtocols.Http2;
            });
            kestrelOptions.Limits.Http2.KeepAlivePingDelay = TimeSpan.FromSeconds(30);
            kestrelOptions.Limits.Http2.KeepAlivePingTimeout = TimeSpan.FromSeconds(10);
        });

        webAppBuilder.Services.AddGrpc(grpcServiceOptions =>
        {
            grpcServiceOptions.MaxReceiveMessageSize = 16 * 1024 * 1024;
            grpcServiceOptions.MaxSendMessageSize = 16 * 1024 * 1024;
            grpcServiceOptions.Interceptors.Add<RpcServerInterceptor>();
        });
        webAppBuilder.Services.AddSingleton(new RpcServerInterceptor(() => IsReady));
        webAppBuilder.Services.AddGrpcReflection();
        webAppBuilder.Services.AddGrpcHealthChecks()
            .AddCheck("self", () => IsReady ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Not ready"));

        var daemonRpcImpl = DiContainer.Global.MustGet<DaemonRpcImpl>();
        webAppBuilder.Services.AddSingleton(daemonRpcImpl);
        configureServices?.Invoke(webAppBuilder.Services);

        var webApplication = webAppBuilder.Build();
        webApplication.MapGrpcService<DaemonRpcImpl>();
        webApplication.MapGrpcHealthChecksService();
        webApplication.MapGrpcReflectionService();
        mapServices?.Invoke(webApplication);

        await webApplication.StartAsync();
        _app = webApplication;
        Serilog.Log.Information("RpcServer 已监听内部 HTTP/2 gRPC 端口: :{Port} (process={Process})", listenPort, NodeContext.ProcessName);
    }

    public async Task StopAsync()
    {
        Interlocked.Exchange(ref _ready, 0);
        if (_app is not null)
        {
            using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await _app.StopAsync(cancellationTokenSource.Token);
            }
            catch (Exception exception)
            {
                Serilog.Log.Warning(exception, "RpcServer 优雅停止超时或异常");
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
            _app = null;
        }
    }
}
