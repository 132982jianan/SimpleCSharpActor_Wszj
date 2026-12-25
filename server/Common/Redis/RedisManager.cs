using Common.Config;
using Serilog;
using StackExchange.Redis;

namespace Common.Redis;

/// <summary>Redis 多路复用客户端管理器（硬性约定：业务禁止分布式锁与 Lua 脚本，SetNxEx 仅限运维调时）</summary>
public sealed class RedisManager : IAsyncDisposable
{
    private readonly ConnectionMultiplexer _mux;
    private readonly IDatabase _db;

    private static RedisManager? _global;
    public static RedisManager Global
    {
        get
        {
            return _global ?? throw new InvalidOperationException("RedisManager 尚未初始化");
        }
    }

    public static RedisManager? TryGlobal
    {
        get
        {
            return _global;
        }
    }

    public IDatabase Database
    {
        get
        {
            return _db;
        }
    }

    private RedisManager(ConnectionMultiplexer connectionMultiplexer, int databaseIndex)
    {
        _mux = connectionMultiplexer;
        _db = connectionMultiplexer.GetDatabase(databaseIndex);
    }

    public static async Task<RedisManager> InitAsync()
    {
        RedisKeyExtensions.ValidateUniqueKeys();
        var redisConfig = await ConfigLoader.LoadRedisConfigAsync();
        var configurationOptions = new ConfigurationOptions
        {
            EndPoints = { { redisConfig.Host, redisConfig.Port } },
            Password = string.IsNullOrWhiteSpace(redisConfig.Password) ? null : redisConfig.Password,
            DefaultDatabase = redisConfig.Database,
            AbortOnConnectFail = false,
            ConnectTimeout = 10000,
            SyncTimeout = 10000
        };

        var connectionMultiplexer = await ConnectionMultiplexer.ConnectAsync(configurationOptions);
        var redisManager = new RedisManager(connectionMultiplexer, redisConfig.Database);
        await redisManager._db.PingAsync();
        _global = redisManager;
        Serilog.Log.Information("Redis 连接成功: {Host}:{Port}, db={Db}", redisConfig.Host, redisConfig.Port, redisConfig.Database);
        return redisManager;
    }

    public async Task<string?> GetStringAsync(string redisKey)
    {
        var redisValue = await _db.StringGetAsync(redisKey);
        return redisValue.HasValue ? redisValue.ToString() : null;
    }

    public Task SetStringAsync(string redisKey, string value)
    {
        return _db.StringSetAsync(redisKey, value);
    }

    public Task<bool> SetNxExAsync(string redisKey, string value, int ttlSeconds)
    {
        return _db.StringSetAsync(redisKey, value, TimeSpan.FromSeconds(ttlSeconds), When.NotExists);
    }

    public Task DelAsync(string redisKey)
    {
        return _db.KeyDeleteAsync(redisKey);
    }

    public Task HSetAsync(string redisKey, string hashField, string value)
    {
        return _db.HashSetAsync(redisKey, hashField, value);
    }

    public async Task<string?> HGetAsync(string redisKey, string hashField)
    {
        var redisValue = await _db.HashGetAsync(redisKey, hashField);
        return redisValue.HasValue ? redisValue.ToString() : null;
    }

    public Task HDelAsync(string redisKey, string hashField)
    {
        return _db.HashDeleteAsync(redisKey, hashField);
    }

    public async Task<string?[]> HMGetAsync(string redisKey, IReadOnlyList<string> hashFields)
    {
        var redisFields = hashFields.Select(hashField => (RedisValue)hashField).ToArray();
        var redisValues = await _db.HashGetAsync(redisKey, redisFields);
        return redisValues.Select(redisValue => redisValue.HasValue ? redisValue.ToString() : null).ToArray();
    }

    public Task<double?> ZScoreAsync(string redisKey, string member)
    {
        return _db.SortedSetScoreAsync(redisKey, member);
    }

    public Task ZAddAsync(string redisKey, string member, double score)
    {
        return _db.SortedSetAddAsync(redisKey, member, score);
    }

    public async Task<List<(string Member, double Score)>> ZRevRangeWithScoresAsync(string redisKey, long startIndex, long stopIndex)
    {
        var sortedSetEntries = await _db.SortedSetRangeByRankWithScoresAsync(redisKey, startIndex, stopIndex, Order.Descending);
        var standings = new List<(string, double)>(sortedSetEntries.Length);
        foreach (var sortedSetEntry in sortedSetEntries)
        {
            if (sortedSetEntry.Element.HasValue)
            {
                standings.Add((sortedSetEntry.Element.ToString(), sortedSetEntry.Score));
            }
        }
        return standings;
    }

    public async Task<long?> ZRevRankAsync(string redisKey, string member)
    {
        return await _db.SortedSetRankAsync(redisKey, member, Order.Descending);
    }

    public async Task<long> CurrentRedisTimeMillisAsync()
    {
        try
        {
            var timeResult = (RedisResult[]?)await _db.ExecuteAsync("TIME");
            if (timeResult is { Length: >= 2 }
                && long.TryParse((string?)timeResult[0], out var epochSeconds)
                && long.TryParse((string?)timeResult[1], out var microseconds))
            {
                return epochSeconds * 1000L + microseconds / 1000L;
            }
        }
        catch
        {
            // fallback to local UTC
        }
        return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    public ValueTask DisposeAsync()
    {
        return _mux.DisposeAsync();
    }
}
