using Center.Modules.CrossMapRoute;
using Center.Modules.Match.Actor;
using Center.Modules.Player;
using Common.Di;
using Common.Modules.Config;
using Common.Proto;
using Common.Rpc;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Center.Modules.Match.Manager;

/*
功能：Center 跨服组队副本与 1v1/3v3 竞技场匹配撮合管理器，运行于 MatchActor 邮箱上下文。
*/
public sealed class MatchManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private CrossMapRouteService _crossMapRouteService = null!;
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;
    [Inject] private Cluster _cluster = null!;

    /*
    功能：（Center.MatchActor 邮箱内）获取或初始化跨服匹配状态。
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
    功能：（Center.MatchActor 邮箱内 -> CrossMapRouteService / Game）校验入队条件并加入匹配队列，满员时申请跨服动态副本并通知各成员所在 Game 切服传送。
    */
    public async Task<CenterMatchStartAnswer> HandleMatchStartAsync(MatchActor actor, CenterMatchStartAsk startAsk)
    {
        // 1. 获取 MatchActor 状态并校验角色当前未在匹配队列中
        var state = EnsureMatchState(actor);
        if (state.RoleQueueKeyMap.ContainsKey(startAsk.RoleId))
        {
            return new CenterMatchStartAnswer { Ok = false, ErrorCode = (int)ErrorCode.MatchAlreadyInQueue, Message = "已在匹配队列中" };
        }

        // 2. 解析匹配模式对应的副本 ID 与成局人数，并校验副本配置存在
        var request = startAsk.Req ?? new MatchStartReq();
        var (dungeonId, requiredCount) = ResolveMatchRequirement(request.MatchMode, request.DungeonId);
        var dungeonConfig = _mmoConfigModule.Tables.TbDungeonConfig.GetOrDefault(dungeonId);
        if (dungeonConfig is null)
        {
            return new CenterMatchStartAnswer { Ok = false, ErrorCode = (int)ErrorCode.DungeonNotFound, Message = "匹配副本配置不存在" };
        }

        // 3. 将角色加入对应模式与副本的排队队列，并建立角色到队列键的反向索引
        var queueKey = $"{request.MatchMode}:{dungeonId}";
        if (!state.Queues.TryGetValue(queueKey, out var queueList))
        {
            queueList = new List<MatchQueueEntry>();
            state.Queues[queueKey] = queueList;
        }

        queueList.Add(new MatchQueueEntry
        {
            RoleId = startAsk.RoleId,
            SectorId = startAsk.SectorId,
            CurrentNodeId = startAsk.CurrentNodeId > 0 ? startAsk.CurrentNodeId : startAsk.SectorId,
            RoleName = startAsk.RoleName,
            MatchMode = request.MatchMode,
            DungeonId = dungeonId
        });
        state.RoleQueueKeyMap[startAsk.RoleId] = queueKey;

        // 4. 若队列人数达到成局阈值，则出队成局、在跨服节点创建动态副本并向各成员所在 Game 发送跨服传送指令
        var queuedCount = queueList.Count;
        if (queueList.Count >= requiredCount)
        {
            var matchedEntries = queueList.Take(requiredCount).ToList();
            queueList.RemoveRange(0, requiredCount);
            foreach (var entry in matchedEntries)
            {
                state.RoleQueueKeyMap.Remove(entry.RoleId);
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

        // 5. 返回入队成功应答与当前队列人数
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
    功能：（Center.MatchActor 邮箱内）校验角色在队列中后将其从匹配队列与反向索引中移除。
    */
    public Task<CenterMatchCancelAnswer> HandleMatchCancelAsync(MatchActor actor, CenterMatchCancelAsk cancelAsk)
    {
        // 1. 获取 MatchActor 状态并尝试移除角色所在队列索引
        var state = EnsureMatchState(actor);
        if (!state.RoleQueueKeyMap.Remove(cancelAsk.RoleId, out var queueKey))
        {
            return Task.FromResult(new CenterMatchCancelAnswer { Ok = false, ErrorCode = (int)ErrorCode.MatchNotInQueue, Message = "当前未在匹配队列中" });
        }

        // 2. 从对应匹配队列列表中清理该角色记录
        if (state.Queues.TryGetValue(queueKey, out var queueList))
        {
            queueList.RemoveAll(entry => entry.RoleId == cancelAsk.RoleId);
        }

        // 3. 返回取消匹配成功应答
        return Task.FromResult(new CenterMatchCancelAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new MatchCancelResp { Code = ErrorCode.ErrOk }
        });
    }

    /*
    功能：（Center.MatchActor 邮箱内）根据匹配模式推导目标副本 ID 与所需成局人数。
    */
    private static (int DungeonId, int RequiredCount) ResolveMatchRequirement(int matchMode, int requestedDungeonId)
    {
        return matchMode switch
        {
            (int)MatchMode.Arena1V1 => (4, 2),
            (int)MatchMode.Arena3V3 => (5, 6),
            _ => (requestedDungeonId > 0 ? requestedDungeonId : 2, 2)
        };
    }
}
