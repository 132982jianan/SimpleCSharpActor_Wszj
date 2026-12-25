using Common.Di;
using Common.Http;
using Insight.Modules.Cluster.Model;
using Microsoft.AspNetCore.Http;

namespace Insight.Modules.Cluster.Controller;

/*
 功能：POST /api/config/reload 控制器，触发全集群节点热重载 Luban 策划配置表。
 */
[HttpEndpoint(HttpVerb.Post, "/api/config/reload")]
public sealed class ReloadConfigController : IHttpController<ReloadConfigRequest, List<NodeConfigReloadResponse>>
{
    [Inject] private ClusterInspectService _clusterInspectService = null!;

    public Task<List<NodeConfigReloadResponse>> HandleAsync(HttpContext httpContext, ReloadConfigRequest reloadConfigRequest)
    {
        return _clusterInspectService.ReloadAllConfigsAsync(reloadConfigRequest);
    }
}
