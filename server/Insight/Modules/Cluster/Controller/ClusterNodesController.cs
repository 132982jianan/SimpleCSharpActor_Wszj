using Common.Di;
using Common.Http;
using Insight.Modules.Cluster.Model;
using Microsoft.AspNetCore.Http;

namespace Insight.Modules.Cluster.Controller;

/*
 功能：GET /api/nodes（兼容 /api/cluster/nodes）控制器，巡检全集群在线节点运行状态。
 */
[HttpEndpoint(HttpVerb.Get, "/api/nodes", "/api/cluster/nodes")]
public sealed class ClusterNodesController : IHttpController<ClusterNodesRequest, List<ClusterNodeStatusResponse>>
{
    [Inject] private ClusterInspectService _clusterInspectService = null!;

    public Task<List<ClusterNodeStatusResponse>> HandleAsync(HttpContext httpContext, ClusterNodesRequest clusterNodesRequest)
    {
        return _clusterInspectService.InspectAllNodesAsync(clusterNodesRequest);
    }
}
