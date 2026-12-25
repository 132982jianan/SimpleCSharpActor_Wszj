using Center.Modules.CrossMapRoute;
using Center.Modules.CrossMapRoute.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>CrossMapRouteActor 邮箱消息绑定器</summary>
public sealed class CrossMapRouteActorHandler : IActorHandler
{
    [Inject] private CrossMapRouteService _crossMapRouteService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<CrossMapRouteActor, CrossMapRouteActorId, CrossMapRouteActorState>();

        /*******************非玩家请求*******************/

        //功能：（Game -> Center.CrossMapRouteActor）为玩家分配负载最低的跨服公共大地图节点与分线预占。
        actorGroup.ProtoRequestSpawn<CenterRouteCrossMapAsk, CenterRouteCrossMapAnswer>((actor, routeAsk, _) => _crossMapRouteService.HandleRouteCrossPublicMapAsync(actor, routeAsk));

        //功能：（Game -> Center.CrossMapRouteActor）汇总全部跨服节点指定地图的分线负载列表。
        actorGroup.ProtoRequestSpawn<CenterQueryCrossLinesAsk, CenterQueryCrossLinesAnswer>((actor, queryAsk, _) => _crossMapRouteService.HandleQueryCrossMapLinesAsync(actor, queryAsk));

        //功能：（CrossGame -> Center.CrossMapRouteActor）回收已关闭的动态副本实例路由。
        actorGroup.ProtoRequestSpawn<CenterMapClosedAsk, CenterMapClosedAnswer>((actor, closedAsk, _) => _crossMapRouteService.HandleDynamicMapClosedAsync(actor, closedAsk));
    }
}
