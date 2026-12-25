using Common.Context;
using Common.Di;
using Common.Modules.GameTime;
using Common.Time;
using Insight.Modules.GameTime.Model;
using Rpc;

namespace Insight.Modules.GameTime.Manager;

/*
 功能：Insight 分布式逻辑时钟推进、设定与重置归零管理器（Redis 分布式锁 + 偏移持久化 + 全集群 DaemonRpc 同步）。
 */
public sealed class InsightTimeManager
{
    [Inject] private GameTimeOffsetManager _gameTimeOffsetManager = null!;
    [Inject] private Common.Rpc.Cluster _cluster = null!;

    /*
     功能：（运维 HTTP -> Insight）读取本节点全局逻辑时钟快照并返回系统时间、逻辑时间、偏移量与日期键。
     */
    public GameTimeResponse GetCurrentTime()
    {
        var gameClock = GameClock.Global;
        return new GameTimeResponse
        {
            SystemTimeMillis = gameClock.SystemTimeMillis,
            GameTimeMillis = gameClock.NowMillis,
            OffsetMillis = gameClock.OffsetMillis,
            DayKey = gameClock.CurrentDayKey(),
            Timezone = GameClock.TimezoneName
        };
    }

    /*
     功能：（Insight HTTP -> Redis + 全集群各节点 DaemonRpc）加分布式锁计算目标偏移、持久化至 Redis 并并发同步全集群逻辑时钟。
     */
    public async Task<UpdateGameTimeResponse> UpdateGameTimeAsync(UpdateGameTimeRequest updateGameTimeRequest)
    {
        // 1. 规范化并校验调时操作类型非空
        var gameClock = GameClock.Global;
        var operation = (updateGameTimeRequest.Operation ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(operation))
        {
            return BuildErrorResponse("operation 不能为空");
        }

        // 2. 抢占 Redis 分布式调时互斥锁，避免并发调时冲突
        var lockAcquired = await _gameTimeOffsetManager.TryAcquireUpdateLockAsync();
        if (!lockAcquired)
        {
            return BuildErrorResponse("其他运维调时操作正在进行中，请稍后重试");
        }

        try
        {
            // 3. 按操作类型（RESET / ADD_HOURS / NEXT_DAY / NEXT_WEEK / SET）计算目标偏移量并执行防回退校验
            var isReset = operation == "RESET";
            long targetOffsetMillis;

            if (isReset)
            {
                targetOffsetMillis = 0L;
            }
            else if (operation == "ADD_HOURS")
            {
                var deltaHours = updateGameTimeRequest.DeltaHours ?? 0;
                if (deltaHours <= 0)
                {
                    return BuildErrorResponse("ADD_HOURS 必须提供正数 deltaHours");
                }
                targetOffsetMillis = gameClock.OffsetMillis + deltaHours * 3_600_000L;
            }
            else if (operation == "NEXT_DAY")
            {
                var nextDayStartMillis = gameClock.NextShanghaiDayStartMillis();
                targetOffsetMillis = Math.Max(gameClock.OffsetMillis, nextDayStartMillis - gameClock.SystemTimeMillis);
            }
            else if (operation == "NEXT_WEEK")
            {
                var nextWeekStartMillis = gameClock.NextShanghaiWeekStartMillis();
                targetOffsetMillis = Math.Max(gameClock.OffsetMillis, nextWeekStartMillis - gameClock.SystemTimeMillis);
            }
            else if (operation == "SET")
            {
                if (!updateGameTimeRequest.TargetTimeMillis.HasValue)
                {
                    return BuildErrorResponse("SET 必须提供 targetTimeMillis");
                }
                var candidateOffsetMillis = updateGameTimeRequest.TargetTimeMillis.Value - gameClock.SystemTimeMillis;
                if (candidateOffsetMillis < gameClock.OffsetMillis)
                {
                    return BuildErrorResponse("常规 SET 调时禁止回退，如需归零请使用 RESET");
                }
                targetOffsetMillis = candidateOffsetMillis;
            }
            else
            {
                return BuildErrorResponse($"不支持的调时操作: {operation}");
            }

            // 4. 将最新偏移持久化写入 Redis，保障新启动节点恢复一致的逻辑时钟
            await _gameTimeOffsetManager.SaveOffsetToRedisAsync(targetOffsetMillis);

            // 5. 并发向全集群各节点 DaemonRpc 下发重置或调时指令，并应用本节点偏移
            var targetTimeMillis = gameClock.SystemTimeMillis + targetOffsetMillis;
            List<NodeGameTimeSyncResult> nodeResults;

            if (isReset)
            {
                var resetResults = await _cluster.CallAllDaemonAsync((daemonRpcClient, callOptions) =>
                    daemonRpcClient.ResetGameTimeAsync(new DaemonResetTimeAsk(), callOptions));
                gameClock.ApplyOffset(0L, true);
                nodeResults = resetResults.Select(daemonResult => new NodeGameTimeSyncResult
                {
                    NodeKind = daemonResult.Node.Kind.ToLowerName(),
                    NodeId = daemonResult.Node.NodeId.Id,
                    Applied = daemonResult.Response?.Ok ?? false,
                    CurrentOffsetMillis = 0L,
                    CurrentGameTimeMillis = daemonResult.Response?.CurrentTimeMillis ?? gameClock.NowMillis,
                    Message = daemonResult.Response?.Message ?? daemonResult.Error ?? "不可达"
                }).OrderBy(nodeResult => nodeResult.NodeKind).ThenBy(nodeResult => nodeResult.NodeId).ToList();
            }
            else
            {
                var updateResults = await _cluster.CallAllDaemonAsync((daemonRpcClient, callOptions) =>
                    daemonRpcClient.UpdateGameTimeAsync(new DaemonUpdateTimeAsk { TargetTimeMillis = targetTimeMillis }, callOptions));
                gameClock.ApplyOffset(targetOffsetMillis, false);
                nodeResults = updateResults.Select(daemonResult => new NodeGameTimeSyncResult
                {
                    NodeKind = daemonResult.Node.Kind.ToLowerName(),
                    NodeId = daemonResult.Node.NodeId.Id,
                    Applied = daemonResult.Response?.Ok ?? false,
                    CurrentOffsetMillis = daemonResult.Response?.OffsetMillis ?? targetOffsetMillis,
                    CurrentGameTimeMillis = daemonResult.Response?.CurrentTimeMillis ?? gameClock.NowMillis,
                    Message = daemonResult.Response?.Message ?? daemonResult.Error ?? "不可达"
                }).OrderBy(nodeResult => nodeResult.NodeKind).ThenBy(nodeResult => nodeResult.NodeId).ToList();
            }

            // 6. 汇总各节点同步结果并返回最新逻辑时钟快照
            return new UpdateGameTimeResponse
            {
                Ok = true,
                Message = isReset ? "逻辑时钟已重置归零" : $"逻辑时钟已更新 ({operation})",
                SystemTimeMillis = gameClock.SystemTimeMillis,
                GameTimeMillis = gameClock.NowMillis,
                OffsetMillis = gameClock.OffsetMillis,
                DayKey = gameClock.CurrentDayKey(),
                Timezone = GameClock.TimezoneName,
                CleanedExpiredReplays = 0L,
                NodeResults = nodeResults
            };
        }
        finally
        {
            // 7. 释放 Redis 分布式调时互斥锁
            await _gameTimeOffsetManager.ReleaseUpdateLockAsync();
        }
    }

    /*
     功能：（Insight 内部）基于当前全局时钟快照构造失败态调时响应。
     */
    private static UpdateGameTimeResponse BuildErrorResponse(string errorMessage)
    {
        var gameClock = GameClock.Global;
        return new UpdateGameTimeResponse
        {
            Ok = false,
            Message = errorMessage,
            SystemTimeMillis = gameClock.SystemTimeMillis,
            GameTimeMillis = gameClock.NowMillis,
            OffsetMillis = gameClock.OffsetMillis,
            DayKey = gameClock.CurrentDayKey(),
            Timezone = GameClock.TimezoneName
        };
    }
}
