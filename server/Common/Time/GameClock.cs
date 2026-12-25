using System.Threading.Channels;
using Serilog;

namespace Common.Time;

/// <summary>
/// 分布式逻辑时钟（Asia/Shanghai 业务时区）：
/// - 常规调时禁止回退，Insight 重置操作可 forceReset 清零偏移；
/// - 使用 DropOldest Channel 合并通知全部注册的 IGameTimeListener。
/// </summary>
public sealed class GameClock
{
    private long _offsetMillis;
    private readonly List<IGameTimeListener> _listeners = new();
    private readonly object _listenerLock = new();
    private readonly Channel<(long Offset, long Now, bool IsReset)> _notifyChannel =
        Channel.CreateBounded<(long, long, bool)>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
    private readonly CancellationTokenSource _cts = new();

    public static TimeZoneInfo ShanghaiTimeZone { get; } = ResolveShanghaiTimeZone();
    public static string TimezoneName
    {
        get
        {
            return "Asia/Shanghai";
        }
    }

    public static GameClock Global { get; } = new();

    private GameClock()
    {
        _ = Task.Run(DispatchLoopAsync);
    }

    private static TimeZoneInfo ResolveShanghaiTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");
        }
        catch
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone("Asia/Shanghai", TimeSpan.FromHours(8), "China Standard Time", "China Standard Time");
            }
        }
    }

    /// <summary>当前物理系统时间戳（毫秒）</summary>
    public long SystemTimeMillis
    {
        get
        {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
    }

    /// <summary>当前逻辑时钟偏移量（毫秒）</summary>
    public long OffsetMillis
    {
        get
        {
            return Interlocked.Read(ref _offsetMillis);
        }
    }

    /// <summary>当前分布式逻辑时间戳（毫秒）</summary>
    public long NowMillis
    {
        get
        {
            return SystemTimeMillis + OffsetMillis;
        }
    }

    /// <summary>当前逻辑时间对应的 UTC DateTime</summary>
    public DateTime NowUtc
    {
        get
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(NowMillis).UtcDateTime;
        }
    }

    /// <summary>当前逻辑时间对应的上海业务日期字符串（YYYY-MM-DD）</summary>
    public string CurrentDayKey()
    {
        return FormatShanghaiDayKey(NowMillis);
    }

    /// <summary>格式化指定时间戳为上海业务日期（YYYY-MM-DD）</summary>
    public static string FormatShanghaiDayKey(long epochMillis)
    {
        var utcDateTimeOffset = DateTimeOffset.FromUnixTimeMilliseconds(epochMillis);
        var shanghaiDateTimeOffset = TimeZoneInfo.ConvertTime(utcDateTimeOffset, ShanghaiTimeZone);
        return shanghaiDateTimeOffset.ToString("yyyy-MM-dd");
    }

    /// <summary>获取当前逻辑时间所在上海业务日的下一天零点时间戳（毫秒）</summary>
    public long NextShanghaiDayStartMillis()
    {
        var nowUtcOffset = DateTimeOffset.FromUnixTimeMilliseconds(NowMillis);
        var shanghaiNow = TimeZoneInfo.ConvertTime(nowUtcOffset, ShanghaiTimeZone);
        var nextDayLocal = new DateTime(shanghaiNow.Year, shanghaiNow.Month, shanghaiNow.Day, 0, 0, 0, DateTimeKind.Unspecified).AddDays(1);
        var nextDayOffset = new DateTimeOffset(nextDayLocal, ShanghaiTimeZone.GetUtcOffset(nextDayLocal));
        return nextDayOffset.ToUnixTimeMilliseconds();
    }

    /// <summary>获取当前逻辑时间所在上海业务周的下周一零点时间戳（毫秒）</summary>
    public long NextShanghaiWeekStartMillis()
    {
        var nowUtcOffset = DateTimeOffset.FromUnixTimeMilliseconds(NowMillis);
        var shanghaiNow = TimeZoneInfo.ConvertTime(nowUtcOffset, ShanghaiTimeZone);
        var daysUntilMonday = ((int)DayOfWeek.Monday - (int)shanghaiNow.DayOfWeek + 7) % 7;
        if (daysUntilMonday == 0)
        {
            daysUntilMonday = 7;
        }
        var nextMondayLocal = new DateTime(shanghaiNow.Year, shanghaiNow.Month, shanghaiNow.Day, 0, 0, 0, DateTimeKind.Unspecified).AddDays(daysUntilMonday);
        var nextMondayOffset = new DateTimeOffset(nextMondayLocal, ShanghaiTimeZone.GetUtcOffset(nextMondayLocal));
        return nextMondayOffset.ToUnixTimeMilliseconds();
    }

    public void RegisterListener(IGameTimeListener gameTimeListener)
    {
        lock (_listenerLock)
        {
            if (!_listeners.Contains(gameTimeListener))
            {
                _listeners.Add(gameTimeListener);
            }
        }
    }

    /// <summary>应用新的逻辑时钟偏移量；常规调时不允许回退，forceReset=true 时允许清零或回退</summary>
    public (bool Applied, long CurrentOffset, string Message) ApplyOffset(long newOffsetMillis, bool forceReset)
    {
        if (newOffsetMillis < 0)
        {
            return (false, OffsetMillis, "偏移量不能为负数");
        }

        while (true)
        {
            var currentOffsetMillis = Interlocked.Read(ref _offsetMillis);
            if (!forceReset && newOffsetMillis < currentOffsetMillis)
            {
                return (false, currentOffsetMillis, $"常规调时禁止回退（current={currentOffsetMillis}ms, target={newOffsetMillis}ms）");
            }
            if (Interlocked.CompareExchange(ref _offsetMillis, newOffsetMillis, currentOffsetMillis) == currentOffsetMillis)
            {
                var updatedGameTimeMillis = SystemTimeMillis + newOffsetMillis;
                _notifyChannel.Writer.TryWrite((newOffsetMillis, updatedGameTimeMillis, forceReset));
                return (true, newOffsetMillis, "OK");
            }
        }
    }

    private async Task DispatchLoopAsync()
    {
        try
        {
            await foreach (var (newOffsetMillis, newGameTimeMillis, isReset) in _notifyChannel.Reader.ReadAllAsync(_cts.Token))
            {
                List<IGameTimeListener> listenerSnapshot;
                lock (_listenerLock)
                {
                    listenerSnapshot = _listeners.ToList();
                }

                foreach (var gameTimeListener in listenerSnapshot)
                {
                    try
                    {
                        await gameTimeListener.OnGameTimeChangedAsync(newOffsetMillis, newGameTimeMillis, isReset);
                    }
                    catch (Exception exception)
                    {
                        Serilog.Log.Error(exception, "GameTimeListener {Listener} 回调异常", gameTimeListener.GetType().Name);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
