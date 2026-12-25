using System.Collections.Concurrent;
using Common.Di;
using Common.Nacos;
using Common.Rpc;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Center.Modules.CrossMapRoute.Manager;

/*
 功能：跨服公共大地图分线路由与跨服动态副本分配管理器，基于 ConcurrentDictionary 无锁并发执行，查线时并发扇出全部跨服节点。
 */
public sealed class CrossMapRouteManager
{
    [Inject] private Cluster _cluster = null!;

    private readonly ConcurrentDictionary<long, int> _activeDynamicMaps = new();

    /*
     功能：（CenterRpcImpl -> CrossMapRouteManager -> CrossGame）无锁并发挑选目标跨服节点并申请公共图分线路由与预留令牌。
     */
    public async Task<CenterRouteCrossMapAnswer> HandleRouteCrossPublicMapAsync(CenterRouteCrossMapAsk routeAsk)
    {
        var crossNode = NacosServiceDiscovery.Global.ChooseCrossGame();
        if (crossNode is null)
        {
            return new CenterRouteCrossMapAnswer
            {
                Ok = false,
                ErrorCode = (int)ErrorCode.ErrServerBusy
            };
        }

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
     功能：（CenterRpcImpl -> CrossMapRouteManager -> 全部 CrossGame）并发扇出查询全部在线跨服节点的分线人数负载并合并返回。
     */
    public async Task<CenterQueryCrossLinesAnswer> HandleQueryCrossMapLinesAsync(CenterQueryCrossLinesAsk queryAsk)
    {
        var crossNodes = NacosServiceDiscovery.Global.GetCrossGameNodes();
        var mergedResponse = new MapLineListResp
        {
            Code = ErrorCode.ErrOk,
            MapId = queryAsk.MapId
        };

        var queryTasks = crossNodes.Select(async crossNode =>
        {
            var nodeLinesAnswer = await _cluster.CallGameAsync(crossNode.NodeId.Id, (gameRpcClient, callOptions) =>
                gameRpcClient.QueryMapLinesAsync(new GameQueryMapLinesAsk { MapId = queryAsk.MapId }, callOptions));
            return (NodeId: crossNode.NodeId.Id, Answer: nodeLinesAnswer);
        }).ToArray();

        var queryResults = await Task.WhenAll(queryTasks);
        foreach (var (nodeId, nodeLinesAnswer) in queryResults)
        {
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
                    NodeId = nodeId
                });
            }
        }

        return new CenterQueryCrossLinesAnswer
        {
            Ok = true,
            LinesPayload = ByteString.CopyFrom(mergedResponse.ToByteArray())
        };
    }

    /*
     功能：（CrossGame.MapActor -> CrossMapRouteManager）无锁清理已关闭的跨服动态副本实例索引。
     */
    public Task<CenterMapClosedAnswer> HandleDynamicMapClosedAsync(CenterMapClosedAsk closedAsk)
    {
        _activeDynamicMaps.TryRemove(closedAsk.MapInstanceId, out _);
        return Task.FromResult(new CenterMapClosedAnswer { Ok = true });
    }

    /*
     功能：（Center.MatchActor -> CrossMapRouteManager -> CrossGame）选择跨服节点并通过 gRPC 创建动态副本实例并登记活跃索引。
     */
    public async Task<(bool Ok, int CrossNodeId, long MapInstanceId, int LineId, float SpawnX, float SpawnY, float SpawnZ)> CreateCrossDynamicMapAsync(
        int mapId,
        int dungeonId,
        int dungeonType,
        int towerFloor,
        long creatorRoleId)
    {
        var crossNode = NacosServiceDiscovery.Global.ChooseCrossGame();
        if (crossNode is null)
        {
            return (false, 0, 0L, 0, 0f, 0f, 0f);
        }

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

        _activeDynamicMaps[createAnswer.MapInstanceId] = crossNode.NodeId.Id;
        return (true, crossNode.NodeId.Id, createAnswer.MapInstanceId, createAnswer.LineId, createAnswer.SpawnX, createAnswer.SpawnY, createAnswer.SpawnZ);
    }
}
