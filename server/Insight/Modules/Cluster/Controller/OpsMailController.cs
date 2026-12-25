using Common.Di;
using Common.Http;
using Insight.Modules.Cluster.Model;
using Microsoft.AspNetCore.Http;

namespace Insight.Modules.Cluster.Controller;

/// <summary>POST /api/ops/mail 全服/单人运维邮件发送控制器</summary>
[HttpEndpoint(HttpVerb.Post, "/api/ops/mail")]
public sealed class OpsMailController : IHttpController<OpsMailRequest, OpsActionResponse>
{
    [Inject] private ClusterInspectService _clusterInspectService = null!;

    public Task<OpsActionResponse> HandleAsync(HttpContext httpContext, OpsMailRequest opsMailRequest)
    {
        return _clusterInspectService.SendOpsMailAsync(opsMailRequest);
    }
}
