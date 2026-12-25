using Center.Modules.CrossMapRoute.Actor;
using Common.Di;
using Common.Nacos;
using Common.Rpc;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Center.Modules.CrossMapRoute.Manager;

/*
功能：跨服公共大地图分线路由与跨服动态副本分配管理器，负责从 Nacos 挑选跨服节点并经 Cluster gRPC 协同建图与查线。
*/
public sealed class CrossMapRouteManager
{
    [Inject] private Cluster _cluster = null!;

    /*
    功能：（Center.CrossMapRouteActor 邮箱内 -> CrossGame）选择目标跨服节点并转发公共图分线路由请求，返回目标节点、分线及出生点信息。
    */
    public async Task<CenterRouteCrossMapAnswer> HandleRouteCrossPublicMapAsync(
        CrossMapRouteActor actor,
        CenterRouteCrossMapAsk routeAsk)
    {
        // 1. 从 Nacos 服务发现挑选可用跨服游戏节点
        var crossNode = NacosServiceDiscovery.Global.ChooseCrossGame();
        if (crossNode is null)
        {
            return new CenterRouteCrossMapAnswer
            {
                Ok = false,
                ErrorCode = (int)ErrorCode.ErrServerBusy
            };
        }

        // 2. 通过 Cluster gRPC 向目标跨服节点申请目标地图分线与预留令牌
        var lineAnswer = await _cluster.CallGameAsync(crossNode.NodeId.Id, (gameRpcClient, callOptions) =>
            gameRpcClient.RouteMapLineAsync(new GameRouteMapLineAsk
            {
                MapId = routeAsk.MapId,
                PreferredLineId = routeAsk.PreferredLineId
            }, callOptions));

        if (lineAnswer is not { Ok: true })
        {
            return new CenterRouteCrossMapAnswer
            {
                Ok = false,
                ErrorCode = (int)ErrorCode.MapLineNotFound
            };
        }

        // 3. 封装跨服节点路由结果与出生点坐标返回
        return new CenterRouteCrossMapAnswer
        {
            Ok = true,
            TargetCrossNodeId = crossNode.NodeId.Id,
            MapInstanceId = lineAnswer.MapInstanceId,
            LineId = lineAnswer.LineId,
            ReservationToken = lineAnswer.ReservationToken,
            SpawnX = lineAnswer.SpawnX,
            SpawnY = lineAnswer.SpawnY,
            SpawnZ = lineAnswer.SpawnZ
        };
    }

    /*
    功能：（Center.CrossMapRouteActor 邮箱内 -> CrossGame）遍历全部跨服节点汇总指定公共大地图的分线人数负载并序列化返回。
    */
    public async Task<CenterQueryCrossLinesAnswer> HandleQueryCrossMapLinesAsync(
        CrossMapRouteActor actor,
        CenterQueryCrossLinesAsk queryAsk)
    {
        // 1. 获取当前全部在线跨服游戏节点并初始化合并响应体
        var crossNodes = NacosServiceDiscovery.Global.GetCrossGameNodes();
        var mergedResponse = new MapLineListResp
        {
            Code = ErrorCode.ErrOk,
            MapId = queryAsk.MapId
        };

        // 2. 依次查询各跨服节点上的分线信息并合并到统一列表
        foreach (var crossNode in crossNodes)
        {
            var nodeLinesAnswer = await _cluster.CallGameAsync(crossNode.NodeId.Id, (gameRpcClient, callOptions) =>
                gameRpcClient.QueryMapLinesAsync(new GameQueryMapLinesAsk { MapId = queryAsk.MapId }, callOptions));
            if (nodeLinesAnswer is not { Ok: true })
            {
                continue;
            }
            foreach (var lineItem in nodeLinesAnswer.Lines)
            {
                mergedResponse.Lines.Add(new MapLineInfo
                {
                    LineId = lineItem.LineId,
                    PlayerCount = lineItem.PlayerCount,
                    MaxPlayers = lineItem.MaxPlayers,
                    NodeId = crossNode.NodeId.Id
                });
            }
        }

        // 3. 序列化合并后的分线列表负载并返回
        return new CenterQueryCrossLinesAnswer
        {
            Ok = true,
            LinesPayload = ByteString.CopyFrom(mergedResponse.ToByteArray())
        };
    }

    /*
    功能：（Center.CrossMapRouteActor 邮箱内）获取或初始化跨服地图路由状态。
    */
    private static CrossMapRouteActorState EnsureRouteState(CrossMapRouteActor routeActor)
    {
        if (routeActor.State is { } existingState)
        {
            return existingState;
        }

        var routeState = new CrossMapRouteActorState();
        routeActor.SetState(routeState);
        return routeState;
    }

    /*
    功能：（Center.CrossMapRouteActor 邮箱内）从活跃动态副本索引中移除已关闭的跨服副本实例。
    */
    public Task<CenterMapClosedAnswer> HandleDynamicMapClosedAsync(
        CrossMapRouteActor actor,
        CenterMapClosedAsk closedAsk)
    {
        // 1. 获取 CrossMapRouteActor 状态并移除已关闭的动态副本实例 ID
        var state = EnsureRouteState(actor);
        state.ActiveDynamicMaps.Remove(closedAsk.MapInstanceId);

        // 2. 返回确认应答
        return Task.FromResult(new CenterMapClosedAnswer { Ok = true });
    }

    /*
    功能：（Center.MatchActor -> CrossMapRouteManager -> CrossGame）选择跨服节点并通过 gRPC 创建动态副本实例，返回节点与出生点信息。
    */
    public async Task<(bool Ok, int CrossNodeId, long MapInstanceId, int LineId, float SpawnX, float SpawnY, float SpawnZ)> CreateCrossDynamicMapAsync(
        int mapId,
        int dungeonId,
        int dungeonType,
        int towerFloor,
        long creatorRoleId)
    {
        // 1. 从 Nacos 服务发现挑选可用跨服游戏节点
        var crossNode = NacosServiceDiscovery.Global.ChooseCrossGame();
        if (crossNode is null)
        {
            return (false, 0, 0L, 0, 0f, 0f, 0f);
        }

        // 2. 调用目标跨服节点 gRPC 接口创建动态副本实例
        var createAnswer = await _cluster.CallGameAsync(crossNode.NodeId.Id, (gameRpcClient, callOptions) =>
            gameRpcClient.CreateDynamicMapAsync(new GameCreateDynamicMapAsk
            {
                MapId = mapId,
                DungeonId = dungeonId,
                DungeonType = dungeonType,
                TowerFloor = towerFloor,
                CreatorRoleId = creatorRoleId
            }, callOptions));

        if (createAnswer is not { Ok: true })
        {
            return (false, 0, 0L, 0, 0f, 0f, 0f);
        }

        // 3. 返回跨服节点 ID、动态副本实例 ID、分线号及出生点坐标
        return (true, crossNode.NodeId.Id, createAnswer.MapInstanceId, createAnswer.LineId, createAnswer.SpawnX, createAnswer.SpawnY, createAnswer.SpawnZ);
    }
}
