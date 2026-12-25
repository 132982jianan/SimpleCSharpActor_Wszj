using Common.Di;
using Common.Http;
using Insight.Modules.Cluster.Model;
using Microsoft.AspNetCore.Http;

namespace Insight.Modules.Cluster.Controller;

/// <summary>POST /api/ops/marquee 全服跑马灯控制器</summary>
[HttpEndpoint(HttpVerb.Post, "/api/ops/marquee")]
public sealed class OpsMarqueeController : IHttpController<OpsMarqueeRequest, OpsActionResponse>
{
    [Inject] private ClusterInspectService _clusterInspectService = null!;

    public Task<OpsActionResponse> HandleAsync(HttpContext httpContext, OpsMarqueeRequest opsMarqueeRequest)
    {
        return _clusterInspectService.BroadcastMarqueeAsync(opsMarqueeRequest);
    }
}
