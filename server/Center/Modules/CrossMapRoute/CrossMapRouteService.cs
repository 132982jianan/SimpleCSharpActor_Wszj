using Center.Modules.CrossMapRoute.Actor;
using Center.Modules.CrossMapRoute.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.CrossMapRoute;

/*
功能：跨服公共图分线与动态副本调度对外唯一服务入口，负责向 CrossMapRouteActor 投递消息、承接邮箱回调及提供跨服建图能力。
*/
public sealed class CrossMapRouteService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private CrossMapRouteManager _crossMapRouteManager = null!;

    /*
    功能：（CenterRpcImpl -> Center.CrossMapRouteActor）向 CrossMapRouteActor 发起跨服公共大地图分线路由 CallProtoAsync 请求。
    */
    public async Task<CenterRouteCrossMapAnswer> RouteCrossPublicMapAsync(CenterRouteCrossMapAsk routeAsk)
    {
        // 1. 投递跨服公共图分线路由请求至 CrossMapRouteActor 邮箱
        var answer = await _actorManager.CallProtoAsync<CrossMapRouteActorId, CrossMapRouteActorState, CenterRouteCrossMapAsk, CenterRouteCrossMapAnswer>(
            CrossMapRouteActorId.Instance,
            routeAsk);

        // 2. 兜底返回失败应答或路由结果
        return answer ?? new CenterRouteCrossMapAnswer { Ok = false };
    }

    /*
    功能：（CenterRpcImpl -> Center.CrossMapRouteActor）向 CrossMapRouteActor 发起跨服公共图分线列表查询 CallProtoAsync 请求。
    */
    public async Task<CenterQueryCrossLinesAnswer> QueryCrossMapLinesAsync(CenterQueryCrossLinesAsk queryAsk)
    {
        // 1. 投递跨服分线查询请求至 CrossMapRouteActor 邮箱
        var answer = await _actorManager.CallProtoAsync<CrossMapRouteActorId, CrossMapRouteActorState, CenterQueryCrossLinesAsk, CenterQueryCrossLinesAnswer>(
            CrossMapRouteActorId.Instance,
            queryAsk);

        // 2. 兜底返回失败应答或汇总结果
        return answer ?? new CenterQueryCrossLinesAnswer { Ok = false };
    }

    /*
    功能：（CenterRpcImpl -> Center.CrossMapRouteActor）向 CrossMapRouteActor 发起跨服动态副本关闭上报 CallProtoAsync 请求。
    */
    public async Task<CenterMapClosedAnswer> ReportDynamicMapClosedAsync(CenterMapClosedAsk closedAsk)
    {
        // 1. 投递动态副本关闭通知至 CrossMapRouteActor 邮箱
        var answer = await _actorManager.CallProtoAsync<CrossMapRouteActorId, CrossMapRouteActorState, CenterMapClosedAsk, CenterMapClosedAnswer>(
            CrossMapRouteActorId.Instance,
            closedAsk);

        // 2. 兜底返回失败应答或确认结果
        return answer ?? new CenterMapClosedAnswer { Ok = false };
    }

    /*
    功能：（Center.CrossMapRouteActor 邮箱内）受理跨服公共大地图分线路由消息，委托 CrossMapRouteManager 选择跨服节点并分配分线。
    */
    public Task<CenterRouteCrossMapAnswer> HandleRouteCrossPublicMapAsync(CrossMapRouteActor actor, CenterRouteCrossMapAsk routeAsk)
    {
        return _crossMapRouteManager.HandleRouteCrossPublicMapAsync(actor, routeAsk);
    }

    /*
    功能：（Center.CrossMapRouteActor 邮箱内）受理跨服分线列表查询消息，委托 CrossMapRouteManager 汇总全部跨服节点分线负载。
    */
    public Task<CenterQueryCrossLinesAnswer> HandleQueryCrossMapLinesAsync(CrossMapRouteActor actor, CenterQueryCrossLinesAsk queryAsk)
    {
        return _crossMapRouteManager.HandleQueryCrossMapLinesAsync(actor, queryAsk);
    }

    /*
    功能：（Center.CrossMapRouteActor 邮箱内）受理动态副本关闭上报消息，委托 CrossMapRouteManager 清理活跃副本索引。
    */
    public Task<CenterMapClosedAnswer> HandleDynamicMapClosedAsync(CrossMapRouteActor actor, CenterMapClosedAsk closedAsk)
    {
        return _crossMapRouteManager.HandleDynamicMapClosedAsync(actor, closedAsk);
    }

    /*
    功能：（Center.MatchActor -> CrossMapRouteService -> CrossGame）向跨服游戏节点申请创建动态副本实例，委托 CrossMapRouteManager 执行。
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
