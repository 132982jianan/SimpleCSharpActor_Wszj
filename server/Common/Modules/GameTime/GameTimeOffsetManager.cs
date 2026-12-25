using Common.Redis;
using Common.Time;
using Serilog;

namespace Common.Modules.GameTime;

/*
 功能：分布式逻辑时钟偏移 Redis 持久化与调时互斥锁管理器（Redis SET NX EX 锁仅限运维调时使用）。
 */
public sealed class GameTimeOffsetManager
{
    private const string TimeLockSuffix = "game_time_update";

    /*
     功能：（各节点启动 -> Redis）读取已持久化的全局逻辑时钟偏移并强制恢复到本地 GameClock。
     */
    public async Task<long> LoadOffsetFromRedisAsync()
    {
        // 1. 从 Redis 读取偏移字符串并安全解析为非负毫秒偏移量
        var rawOffset = await RedisManager.Global.GetStringAsync(RedisKeyDef.GameTimeOffset.Key());
        var offsetMillis = long.TryParse(rawOffset?.Trim(), out var parsedOffset) ? Math.Max(0L, parsedOffset) : 0L;

        // 2. 强制覆盖同步至本地全局时钟并输出恢复日志
        GameClock.Global.ApplyOffset(offsetMillis, forceReset: true);
        Serilog.Log.Information("已从 Redis 加载分布式逻辑时钟偏移: {Offset}ms", offsetMillis);
        return offsetMillis;
    }

    /*
     功能：（Insight.InsightTimeManager -> Redis）尝试抢占 10 秒过期时间的分布式调时互斥锁。
     */
    public Task<bool> TryAcquireUpdateLockAsync()
    {
        var lockKey = RedisKeyDef.Lock.Key() + TimeLockSuffix;
        return RedisManager.Global.SetNxExAsync(lockKey, "1", 10);
    }

    /*
     功能：（Insight.InsightTimeManager -> Redis）主动删除分布式调时互斥锁键。
     */
    public async Task ReleaseUpdateLockAsync()
    {
        var lockKey = RedisKeyDef.Lock.Key() + TimeLockSuffix;
        await RedisManager.Global.DelAsync(lockKey);
    }

    /*
     功能：（Insight.InsightTimeManager -> Redis）校验目标偏移非负并将其持久化写入 Redis 全局时钟键。
     */
    public async Task SaveOffsetToRedisAsync(long offsetMillis)
    {
        // 1. 校验偏移量非负，防止非法负偏移污染集群时钟
        if (offsetMillis < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offsetMillis), "偏移量不能为负数");
        }

        // 2. 将最新逻辑时钟偏移持久化至 Redis
        await RedisManager.Global.SetStringAsync(RedisKeyDef.GameTimeOffset.Key(), offsetMillis.ToString());
    }
}
