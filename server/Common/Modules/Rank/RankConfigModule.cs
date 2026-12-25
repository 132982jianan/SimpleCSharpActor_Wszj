using cfg;
using Common.Modules.Config;
using Common.Service;

namespace Common.Modules.Rank;

/// <summary>多维排行榜策划配置无锁快照模块</summary>
public sealed class RankConfigModule : IConfigModule, IService
{
    private IReadOnlyDictionary<int, RankConfig> _rankMap = new Dictionary<int, RankConfig>();

    public ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Config;
        }
    }

    public RankConfig? GetById(int rankId)
    {
        return Volatile.Read(ref _rankMap).TryGetValue(rankId, out var rankConfig) ? rankConfig : null;
    }

    public string ResolveRedisKey(RankConfig rankConfig, int sectorId)
    {
        return rankConfig.RedisKey.Replace("{sectorId}", sectorId.ToString(), StringComparison.Ordinal);
    }

    public void OnConfigReloaded(Tables tables)
    {
        var map = new Dictionary<int, RankConfig>(tables.TbRankConfig.DataList.Count);
        foreach (var rankConfig in tables.TbRankConfig.DataList)
        {
            map[rankConfig.RankId] = rankConfig;
        }
        Volatile.Write(ref _rankMap, map);
    }
}
