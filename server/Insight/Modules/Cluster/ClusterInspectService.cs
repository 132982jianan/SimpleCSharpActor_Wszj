using Common.Di;
using Common.Service;
using Insight.Modules.Cluster.Manager;
using Insight.Modules.Cluster.Model;

namespace Insight.Modules.Cluster;

/*
 功能：Insight 集群节点巡检、全服配置热重载与运维通知对外唯一服务入口。
 */
public sealed class ClusterInspectService : IService
{
    [Inject] private ClusterInspectManager _clusterInspectManager = null!;

    /*
     功能：（运维 HTTP -> Insight.ClusterInspectService）触发全集群节点实时运行状态与资源指标巡检。
     */
    public Task<List<ClusterNodeStatusResponse>> InspectAllNodesAsync(ClusterNodesRequest clusterNodesRequest)
    {
        return _clusterInspectManager.InspectAllNodesAsync();
    }

    /*
     功能：（运维 HTTP -> Insight.ClusterInspectService）触发全集群各节点策划配置热重载。
     */
    public Task<List<NodeConfigReloadResponse>> ReloadAllConfigsAsync(ReloadConfigRequest reloadConfigRequest)
    {
        return _clusterInspectManager.ReloadAllConfigsAsync();
    }

    /*
     功能：（运维 HTTP -> Insight.ClusterInspectService）下发全服运营跑马灯公告广播请求。
     */
    public Task<OpsActionResponse> BroadcastMarqueeAsync(OpsMarqueeRequest opsMarqueeRequest)
    {
        return _clusterInspectManager.BroadcastMarqueeAsync(opsMarqueeRequest);
    }

    /*
     功能：（运维 HTTP -> Insight.ClusterInspectService）下发全服或指定角色运维补偿邮件发放请求。
     */
    public Task<OpsActionResponse> SendOpsMailAsync(OpsMailRequest opsMailRequest)
    {
        return _clusterInspectManager.SendOpsMailAsync(opsMailRequest);
    }
}
