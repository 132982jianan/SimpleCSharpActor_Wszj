using System.Text.Json;
using System.Text.Json.Serialization;
using Common.Redis;
using Common.Service;

namespace Common.Modules.Rank;

/*
 功能：排行榜角色展示元数据快照模型（序列化后存于 Redis Hash mmo:rank:meta）。
 */
public sealed class RankPlayerMeta
{
    [JsonPropertyName("targetId")] public long TargetId { get; set; }
    [JsonPropertyName("sectorId")] public int SectorId { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("profession")] public int Profession { get; set; }
    [JsonPropertyName("level")] public int Level { get; set; } = 1;
}

/*
 功能：排行榜单条目标 ID 与真实整数业务分值投影记录。
 */
public sealed record RankStanding(long TargetId, long Value);

/*
 功能：排行榜 Redis ZSet 存储与元数据读写管理器（整数部分为业务分值，小数部分保留同分先达次序）。
 */
public sealed class RankRedisManager : IService
{
    private const long RankTimeUpperBoundMillis = 4_102_444_800_000L;

    public ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Core;
        }
    }

    /*
     功能：（RankRedisManager 内部）将整数业务分值与达成时间戳编码为复合浮点分值，保证同分先达者排名靠前。
     */
    public static double EncodeRankScore(long scoreValue, long epochMillis)
    {
        // 1. 计算距固定时间上限的剩余毫秒数，达成时间越早剩余值越大
        var clampedEpochMillis = Math.Max(1L, epochMillis);
        var remainingMillis = Math.Max(1L, RankTimeUpperBoundMillis - clampedEpochMillis);

        // 2. 归一化为 (0, 1) 小数部分并与真实业务分值相加
        var timeFraction = (double)remainingMillis / RankTimeUpperBoundMillis;
        return scoreValue + timeFraction;
    }

    /*
     功能：（Game/Center 排行写入 -> Redis ZSet）在目标整数分值发生变化时以 Redis 统一时间编码并更新排行榜分值。
     */
    public async Task UpdateRankScoreAsync(string rankRedisKey, long targetId, long scoreValue)
    {
        // 1. 查询榜单已有分值，若真实整数分值未变则直接跳过以保留原达成时间戳
        var redisManager = RedisManager.Global;
        var memberKey = targetId.ToString();
        var existingScore = await redisManager.ZScoreAsync(rankRedisKey, memberKey);
        if (existingScore.HasValue && (long)Math.Floor(existingScore.Value) == scoreValue)
        {
            return;
        }

        // 2. 读取 Redis 服务器统一毫秒时间并编码复合排序分值
        var redisNowMillis = await redisManager.CurrentRedisTimeMillisAsync();
        var encodedScore = EncodeRankScore(scoreValue, redisNowMillis);

        // 3. 写入目标排行榜 ZSet
        await redisManager.ZAddAsync(rankRedisKey, memberKey, encodedScore);
    }

    /*
     功能：（Game/Center 排行写入 -> Redis Hash）将角色展示元数据快照序列化并写入公共元数据哈希表。
     */
    public async Task UpdateMetaAsync(RankPlayerMeta rankPlayerMeta)
    {
        // 1. 将角色元数据对象序列化为 JSON 字符串
        var metaJson = JsonSerializer.Serialize(rankPlayerMeta);

        // 2. 以 TargetId 为字段名写入 Redis 公共元数据 Hash
        await RedisManager.Global.HSetAsync(RedisKeyDef.RankPlayerMetaHash.Key(), rankPlayerMeta.TargetId.ToString(), metaJson);
    }

    /*
     功能：（Game/Center 排行查询 -> Redis ZSet）按降序拉取指定榜单前 N 名条目并向下取整还原真实业务分值。
     */
    public async Task<List<RankStanding>> GetTopRankAsync(string rankRedisKey, int limit)
    {
        // 1. 修正查询条数上限并从 Redis ZSet 降序拉取前 N 条带分值成员
        var safeLimit = Math.Max(1, limit);
        var rawEntries = await RedisManager.Global.ZRevRangeWithScoresAsync(rankRedisKey, 0, safeLimit - 1);

        // 2. 逐条解析目标 ID 并还原真实整数业务分值
        var standings = new List<RankStanding>(rawEntries.Count);
        foreach (var (memberKey, encodedScore) in rawEntries)
        {
            if (long.TryParse(memberKey, out var targetId))
            {
                standings.Add(new RankStanding(targetId, (long)Math.Floor(encodedScore)));
            }
        }
        return standings;
    }

    /*
     功能：（Game/Center 排行查询 -> Redis ZSet）查询目标在指定榜单中的 1-based 排名（未上榜返回 0）。
     */
    public async Task<int> GetTargetRankAsync(string rankRedisKey, long targetId)
    {
        var rankIndex = await RedisManager.Global.ZRevRankAsync(rankRedisKey, targetId.ToString());
        return rankIndex.HasValue ? (int)(rankIndex.Value + 1) : 0;
    }

    /*
     功能：（Game/Center 排行查询 -> Redis ZSet）查询目标在指定榜单中的当前真实整数业务分值（未上榜返回 0）。
     */
    public async Task<long> GetTargetScoreAsync(string rankRedisKey, long targetId)
    {
        var existingScore = await RedisManager.Global.ZScoreAsync(rankRedisKey, targetId.ToString());
        return existingScore.HasValue ? (long)Math.Floor(existingScore.Value) : 0L;
    }

    /*
     功能：（Game/Center 排行查询 -> Redis Hash）批量查询指定角色 ID 集合的榜单展示元数据快照映射。
     */
    public async Task<Dictionary<long, RankPlayerMeta>> GetRankMetasAsync(IReadOnlyList<long> targetIds)
    {
        // 1. 目标列表为空时直接返回空映射，避免无效 Redis 请求
        var metaMap = new Dictionary<long, RankPlayerMeta>();
        if (targetIds.Count == 0)
        {
            return metaMap;
        }

        // 2. 通过 HMGET 批量拉取目标角色的 JSON 元数据快照
        var memberFields = targetIds.Select(targetId => targetId.ToString()).ToList();
        var rawValues = await RedisManager.Global.HMGetAsync(RedisKeyDef.RankPlayerMetaHash.Key(), memberFields);

        // 3. 逐项反序列化并填充 TargetId -> RankPlayerMeta 映射表（容错跳过异常缓存项）
        for (var index = 0; index < targetIds.Count; index++)
        {
            var metaJson = rawValues[index];
            if (string.IsNullOrWhiteSpace(metaJson))
            {
                continue;
            }
            try
            {
                var rankPlayerMeta = JsonSerializer.Deserialize<RankPlayerMeta>(metaJson);
                if (rankPlayerMeta is not null)
                {
                    metaMap[targetIds[index]] = rankPlayerMeta;
                }
            }
            catch
            {
                // 忽略异常格式的缓存项
            }
        }
        return metaMap;
    }
}
