using Common.Di;
using Common.Modules.Rank;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Rank.Manager;

/*
 功能：多维本服与跨服排行榜查询管理器，直接基于 Redis ZSET 与元信息缓存组装排行榜视图。
 */
public sealed class RankManager
{
    [Inject] private RankConfigModule _rankConfigModule = null!;
    [Inject] private RankRedisManager _rankRedisManager = null!;
    [Inject] private PlayerService _playerService = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Redis）按榜单配置解析本服或跨服 Redis Key，批量读取前 N 名榜单、元信息及自身名次/积分并下发客户端。
     */
    public async Task HandleRankListAsync(PlayerActor playerActor, RankListReq rankListReq)
    {
        // 1. 校验目标榜单配置是否存在
        var state = playerActor.MustState();
        var role = state.DbRole;
        var rankCfg = _rankConfigModule.GetById(rankListReq.RankType);
        if (rankCfg is null)
        {
            _playerService.PushToPlayer(state, new RankListResp { Code = ErrorCode.ErrConfigNotFound, RankType = rankListReq.RankType });
            return;
        }

        // 2. 解析本服/跨服 Redis 榜单 Key，拉取前 N 名排行数据与对应角色/公会元信息
        var redisKey = _rankConfigModule.ResolveRedisKey(rankCfg, role.SectorId);
        var limit = rankListReq.TopN > 0 ? Math.Min(rankListReq.TopN, rankCfg.TopN) : rankCfg.TopN;
        var standings = await _rankRedisManager.GetTopRankAsync(redisKey, limit);
        var targetIds = standings.Select(item => item.TargetId).ToList();
        var metas = await _rankRedisManager.GetRankMetasAsync(targetIds);

        // 3. 查询玩家本人或所属公会在该榜单中的当前名次与积分
        var myTargetId = rankListReq.RankType == (int)RankType.Guild ? role.GuildId : role.RoleId;
        var myRank = myTargetId > 0L ? await _rankRedisManager.GetTargetRankAsync(redisKey, myTargetId) : 0;
        var myScore = myTargetId > 0L ? await _rankRedisManager.GetTargetScoreAsync(redisKey, myTargetId) : 0L;

        // 4. 组装榜单条目列表并推送给客户端
        var response = new RankListResp
        {
            Code = ErrorCode.ErrOk,
            RankType = rankListReq.RankType,
            MyRank = myRank,
            MyScore = myScore
        };

        for (var index = 0; index < standings.Count; index++)
        {
            var standing = standings[index];
            metas.TryGetValue(standing.TargetId, out var meta);
            response.Entries.Add(new RankEntry
            {
                Rank = index + 1,
                TargetId = standing.TargetId,
                SectorId = meta?.SectorId ?? role.SectorId,
                Name = meta?.Name ?? $"#{standing.TargetId}",
                Profession = meta?.Profession ?? 0,
                Level = meta?.Level ?? 1,
                Score = standing.Value
            });
        }

        _playerService.PushToPlayer(state, response);
    }
}
