using Common.Di;
using Common.Http;
using Microsoft.AspNetCore.Http;
using Portal.Modules.Game.Model;

namespace Portal.Modules.Game.Controller;

/// <summary>GET /servers 控制器，返回所有可用普通区服列表及跨服就绪标识</summary>
[HttpEndpoint(HttpVerb.Get, "/servers")]
public sealed class ServerListController : IHttpController<ServerListRequest, ServerListResponse>
{
    [Inject] private GameRouteService _gameRouteService = null!;

    public Task<ServerListResponse> HandleAsync(HttpContext httpContext, ServerListRequest serverListRequest)
    {
        return Task.FromResult(_gameRouteService.GetServerList(serverListRequest));
    }
}
