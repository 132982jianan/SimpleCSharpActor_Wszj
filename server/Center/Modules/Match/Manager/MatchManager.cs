using System.Collections.Concurrent;
using Center.Modules.CrossMapRoute;
using Center.Modules.Match.Actor;
using Center.Modules.Cache.CenterPlayerInfo;
using Common.Di;
using Common.Modules.Config;
using Common.Proto;
using Common.Rpc;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Center.Modules.Match.Manager;

/*
 功能：Center 按匹配队列分片的跨服副本与竞技场匹配撮合管理器，运行于 MatchActor(queueKey) 邮箱上下文。
 不同玩法（1v1/3v3/各跨服副本）各自独立 Actor 并发撮合，跨队列防重复排队由并发字典原子保证。
 */
public sealed class MatchManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private CrossMapRouteService _crossMapRouteService = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private Cluster _cluster = null!;

    private readonly ConcurrentDictionary<long, string> _roleActiveQueues = new();

    /*
     功能：（Center.MatchActor 邮箱内）获取或初始化当前匹配队列状态。
     */
    private static MatchActorState EnsureMatchState(MatchActor matchActor)
    {
        if (matchActor.State is { } existingState)
        {
            return existingState;
        }

        var matchState = new MatchActorState();
        matchActor.SetState(matchState);
        return matchState;
    }

    /*
     功能：（Center.MatchService / MatchManager 共用）根据匹配模式推导目标副本 ID、成局人数与分片队列键。
     */
    public static (int DungeonId, int RequiredCount, string QueueKey) ResolveMatchQueue(int matchMode, int requestedDungeonId)
    {
        var (dungeonId, requiredCount) = matchMode switch
        {
            (int)MatchMode.Arena1V1 => (4, 2),
            (int)MatchMode.Arena3V3 => (5, 6),
            _ => (requestedDungeonId > 0 ? requestedDungeonId : 2, 2)
        };
        return (dungeonId, requiredCount, $"{matchMode}:{dungeonId}");
    }

    /*
     功能：（Center.MatchService -> MatchManager）原子占位角色当前所在匹配队列，防止同一玩家并发加入多个队列。
     */
    public bool TryReserveRoleQueue(long roleId, string queueKey)
    {
        return _roleActiveQueues.TryAdd(roleId, queueKey);
    }

    /*
     功能：（Center.MatchService -> MatchManager）查询角色当前所在匹配队列键。
     */
    public string? TryGetRoleQueue(long roleId)
    {
        return _roleActiveQueues.TryGetValue(roleId, out var queueKey) ? queueKey : null;
    }

    /*
     功能：（Center.MatchService / MatchManager）释放角色与指定匹配队列的占位映射。
     */
    public void ReleaseRoleQueue(long roleId, string queueKey)
    {
        _roleActiveQueues.TryRemove(KeyValuePair.Create(roleId, queueKey));
    }

    /*
     功能：（Center.MatchActor 邮箱内 -> CrossMapRouteService / Game）在当前分片队列内串行入队，满员时创建跨服动态副本并通知各成员传送。
     */
    public async Task<CenterMatchStartAnswer> HandleMatchStartAsync(MatchActor matchActor, CenterMatchStartAsk startAsk)
    {
        var request = startAsk.Req ?? new MatchStartReq();
        var (dungeonId, requiredCount, queueKey) = ResolveMatchQueue(request.MatchMode, request.DungeonId);
        var dungeonConfig = _mmoConfigModule.Tables.TbDungeonConfig.GetOrDefault(dungeonId);
        if (dungeonConfig is null)
        {
            ReleaseRoleQueue(startAsk.RoleId, queueKey);
            return new CenterMatchStartAnswer { Ok = false, ErrorCode = (int)ErrorCode.DungeonNotFound, Message = "匹配副本配置不存在" };
        }

        // 1. 获取当前队列独占状态并将角色入队
        var matchState = EnsureMatchState(matchActor);
        matchState.Queue.Add(new MatchQueueEntry
        {
            RoleId = startAsk.RoleId,
            SectorId = startAsk.SectorId,
            CurrentNodeId = startAsk.CurrentNodeId > 0 ? startAsk.CurrentNodeId : startAsk.SectorId,
            RoleName = startAsk.RoleName,
            MatchMode = request.MatchMode,
            DungeonId = dungeonId
        });

        // 2. 若队列人数达到成局阈值，出队成局、释放排队占位并通知各成员切服传送
        var queuedCount = matchState.Queue.Count;
        if (matchState.Queue.Count >= requiredCount)
        {
            var matchedEntries = matchState.Queue.Take(requiredCount).ToList();
            matchState.Queue.RemoveRange(0, requiredCount);
            foreach (var entry in matchedEntries)
            {
                ReleaseRoleQueue(entry.RoleId, queueKey);
            }

            var created = await _crossMapRouteService.CreateCrossDynamicMapAsync(
                dungeonConfig.MapId,
                dungeonConfig.DungeonId,
                dungeonConfig.DungeonType,
                0,
                matchedEntries[0].RoleId);

            if (created.Ok)
            {
                var successPush = new MatchSuccessPush
                {
                    MatchMode = request.MatchMode,
                    TargetMapId = dungeonConfig.MapId,
                    MapInstanceId = created.MapInstanceId
                };
                foreach (var entry in matchedEntries)
                {
                    successPush.MemberNames.Add(entry.RoleName);
                }

                var notifyMsgId = (int)ClientMessageRegistry.ResolveMsgId(successPush);
                var notifyBody = ByteString.CopyFrom(successPush.ToByteArray());

                foreach (var entry in matchedEntries)
                {
                    var snapshot = _playerMgrService.TryGetOnlineSnapshot(entry.RoleId);
                    var currentNodeId = snapshot?.CurrentNodeId ?? entry.CurrentNodeId;
                    _cluster.PostGame(currentNodeId, (gameRpcClient, callOptions) =>
                        gameRpcClient.NotifyCrossTransferAsync(new GameNotifyCrossTransferAsk
                        {
                            RoleId = entry.RoleId,
                            TargetNodeId = created.CrossNodeId,
                            TargetMapId = dungeonConfig.MapId,
                            TargetMapInstanceId = created.MapInstanceId,
                            TargetLineId = created.LineId,
                            SpawnX = created.SpawnX,
                            SpawnY = created.SpawnY,
                            SpawnZ = created.SpawnZ,
                            NotifyMsgId = notifyMsgId,
                            NotifyBody = notifyBody
                        }, callOptions));
                }
            }
        }

        return new CenterMatchStartAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new MatchStartResp
            {
                Code = ErrorCode.ErrOk,
                MatchMode = request.MatchMode,
                QueuedCount = queuedCount
            }
        };
    }

    /*
     功能：（Center.MatchActor 邮箱内）将角色从当前分片匹配队列移除并释放占位映射。
     */
    public Task<CenterMatchCancelAnswer> HandleMatchCancelAsync(MatchActor matchActor, CenterMatchCancelAsk cancelAsk)
    {
        var matchState = EnsureMatchState(matchActor);
        var removedCount = matchState.Queue.RemoveAll(entry => entry.RoleId == cancelAsk.RoleId);
        ReleaseRoleQueue(cancelAsk.RoleId, matchActor.Id.QueueKey);

        if (removedCount <= 0)
        {
            return Task.FromResult(new CenterMatchCancelAnswer { Ok = false, ErrorCode = (int)ErrorCode.MatchNotInQueue, Message = "当前未在匹配队列中" });
        }

        return Task.FromResult(new CenterMatchCancelAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new MatchCancelResp { Code = ErrorCode.ErrOk }
        });
    }
}
