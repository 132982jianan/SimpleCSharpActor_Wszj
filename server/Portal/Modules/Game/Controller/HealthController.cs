using Common.Di;
using Common.Http;
using Microsoft.AspNetCore.Http;
using Portal.Modules.Game.Model;

namespace Portal.Modules.Game.Controller;

/*
 功能：GET /health 控制器，返回全集群在线节点计数与就绪状态。
 */
[HttpEndpoint(HttpVerb.Get, "/health")]
public sealed class HealthController : IHttpController<HealthRequest, HealthResponse>
{
    [Inject] private GameRouteService _gameRouteService = null!;

    public Task<HealthResponse> HandleAsync(HttpContext httpContext, HealthRequest healthRequest)
    {
        return Task.FromResult(_gameRouteService.GetHealthStatus(healthRequest));
    }
}
