using Common.Context;
using Common.Di;
using Common.Modules.Id;
using Game.Modules.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;
using Serilog;

namespace Game.Net;

/// <summary>Game 节点加密 WebSocket 接入服务端（监听 /ws，100% 兼容四端客户端）</summary>
public sealed class GameWsServer : IAsyncDisposable
{
    private WebApplication? _app;
    private readonly CancellationTokenSource _shutdownCts = new();

    public async Task StartAsync()
    {
        var publicWsPort = NodeContext.SelfNodeInfo.PublicWsPort;
        var idService = DiContainer.Global.MustGet<IdService>();
        var sessionService = DiContainer.Global.MustGet<SessionService>();

        var webAppBuilder = WebApplication.CreateSlimBuilder();
        webAppBuilder.Logging.ClearProviders();
        webAppBuilder.WebHost.ConfigureKestrel(kestrelServerOptions =>
        {
            kestrelServerOptions.ListenAnyIP(publicWsPort, listenOptions =>
            {
                listenOptions.Protocols = HttpProtocols.Http1;
            });
        });

        var webApplication = webAppBuilder.Build();
        webApplication.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(30)
        });

        webApplication.Map("/ws", async (HttpContext httpContext) =>
        {
            if (!httpContext.WebSockets.IsWebSocketRequest)
            {
                httpContext.Response.StatusCode = 400;
                await httpContext.Response.WriteAsync("Expected WebSocket request");
                return;
            }

            using var webSocket = await httpContext.WebSockets.AcceptWebSocketAsync();
            var sessionId = idService.NextSessionId();
            var clientConnection = new GameClientConnection(sessionId, webSocket);

            await clientConnection.RunAsync(
                onHandshakeCompleted: connectedClient => sessionService.OnSessionConnected(connectedClient),
                onClientMessage: (msgId, payloadBytes) => sessionService.OnClientMessage(sessionId, msgId, payloadBytes),
                onDisconnected: disconnectReason => sessionService.OnSessionDisconnected(sessionId, disconnectReason),
                serverShutdownToken: _shutdownCts.Token);
        });

        await webApplication.StartAsync();
        _app = webApplication;
        Serilog.Log.Information("GameWsServer 已监听 WebSocket 端口: :{Port}/ws (process={Process})", publicWsPort, NodeContext.ProcessName);
    }

    public async Task StopAsync()
    {
        _shutdownCts.Cancel();
        if (_app is not null)
        {
            using var stopTimeoutSource = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await _app.StopAsync(stopTimeoutSource.Token); } catch { }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
            _app = null;
        }
        _shutdownCts.Dispose();
    }
}
