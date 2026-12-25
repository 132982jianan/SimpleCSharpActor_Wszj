using Center.Modules.CrossMapRoute.Manager;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.CrossMapRoute;

/*
 功能：跨服公共图分线与动态副本调度对外唯一服务入口，基于无锁并发字典与并发扇出查询实现零单点阻塞。
 */
public sealed class CrossMapRouteService : IService
{
    [Inject] private CrossMapRouteManager _crossMapRouteManager = null!;

    /*
     功能：（CenterRpcImpl -> CrossMapRouteService）受理跨服公共大地图分线路由请求。
     */
    public Task<CenterRouteCrossMapAnswer> RouteCrossPublicMapAsync(CenterRouteCrossMapAsk routeAsk)
    {
        return _crossMapRouteManager.HandleRouteCrossPublicMapAsync(routeAsk);
    }

    /*
     功能：（CenterRpcImpl -> CrossMapRouteService）受理跨服公共图分线列表查询请求。
     */
    public Task<CenterQueryCrossLinesAnswer> QueryCrossMapLinesAsync(CenterQueryCrossLinesAsk queryAsk)
    {
        return _crossMapRouteManager.HandleQueryCrossMapLinesAsync(queryAsk);
    }

    /*
     功能：（CenterRpcImpl -> CrossMapRouteService）受理跨服动态副本关闭上报请求。
     */
    public Task<CenterMapClosedAnswer> ReportDynamicMapClosedAsync(CenterMapClosedAsk closedAsk)
    {
        return _crossMapRouteManager.HandleDynamicMapClosedAsync(closedAsk);
    }

    /*
     功能：（Center.MatchActor -> CrossMapRouteService -> CrossGame）向跨服游戏节点申请创建动态副本实例。
     */
    public Task<(bool Ok, int CrossNodeId, long MapInstanceId, int LineId, float SpawnX, float SpawnY, float SpawnZ)> CreateCrossDynamicMapAsync(
        int mapId,
        int dungeonId,
        int dungeonType,
        int towerFloor,
        long creatorRoleId)
    {
        return _crossMapRouteManager.CreateCrossDynamicMapAsync(mapId, dungeonId, dungeonType, towerFloor, creatorRoleId);
    }
}
