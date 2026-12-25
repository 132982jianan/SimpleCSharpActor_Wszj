using Center.Modules.Cache.CenterPlayerInfo;
using Center.Modules.WorldBoss.Actor;
using Common.Db;
using Common.Di;
using Common.Modules.Config;
using Common.Mongo;
using Common.Time;
using MongoDB.Driver;
using Proto;
using Rpc;

namespace Center.Modules.WorldBoss.Manager;

/*
 功能：Center 按区服/跨服分片的世界 Boss 状态排期与击杀跑马灯公告管理器，运行于 WorldBossActor(sectorId) 邮箱上下文。
 */
public sealed class WorldBossManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;

    /*
     功能：（Center.WorldBossActor 邮箱内）获取或初始化当前分片世界 Boss 状态：未初始化时仅加载对应 SectorId 的 Boss 状态并写入 Actor State。
     */
    private static async Task<WorldBossActorState> EnsureWorldBossStateAsync(WorldBossActor worldBossActor)
    {
        if (worldBossActor.State is { } existingState)
        {
            return existingState;
        }

        var sectorId = worldBossActor.Id.SectorId;
        var worldBossState = new WorldBossActorState();
        var docs = await GameDb.Global.DbWorldBoss.Raw.Find(dbWorldBoss => dbWorldBoss.SectorId == sectorId).ToListAsync();
        foreach (var doc in docs)
        {
            worldBossState.BossStates[doc.BossKey] = doc;
        }

        worldBossActor.SetState(worldBossState);
        return worldBossState;
    }

    /*
     功能：（Center.WorldBossActor 邮箱内）查询当前分片（跨服=0 或本服=sectorId）对应的世界 Boss 存活态与下次刷新时间。
     */
    public async Task<CenterWorldBossListAnswer> HandleWorldBossListAsync(WorldBossActor actor, CenterWorldBossListAsk listAsk)
    {
        var state = await EnsureWorldBossStateAsync(actor);
        var isCrossShard = actor.Id.SectorId == 0;
        var nowMillis = GameClock.Global.NowMillis;
        var response = new WorldBossListResp { Code = ErrorCode.ErrOk };
        var worldBossDungeons = _mmoConfigModule.Tables.TbDungeonConfig.DataList
            .Where(item => item.DungeonType == 6 && item.IsCross == isCrossShard);

        foreach (var dungeonConfig in worldBossDungeons)
        {
            var bossKey = isCrossShard ? $"cross:{dungeonConfig.DungeonId}" : $"s{actor.Id.SectorId}:{dungeonConfig.DungeonId}";
            state.BossStates.TryGetValue(bossKey, out var bossDoc);
            var alive = bossDoc is null || bossDoc.Alive || bossDoc.NextRespawnAt <= nowMillis;
            response.Bosses.Add(new WorldBossEntry
            {
                BossId = dungeonConfig.DungeonId,
                BossName = dungeonConfig.Name,
                MapId = dungeonConfig.MapId,
                IsCross = dungeonConfig.IsCross,
                Alive = alive,
                HpPercent = alive ? 100 : 0,
                NextRespawnAt = alive ? 0L : bossDoc?.NextRespawnAt ?? 0L,
                LastKillerName = bossDoc?.LastKillerName ?? string.Empty
            });
        }

        return new CenterWorldBossListAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
     功能：（Center.WorldBossActor 邮箱内 -> Center.CenterPlayerInfoService）记录当前分片世界 Boss 击杀与复活时间落库，并广播击杀跑马灯公告。
     */
    public async Task<CenterWorldBossReportKilledAnswer> HandleWorldBossReportKilledAsync(WorldBossActor actor, CenterWorldBossReportKilledAsk reportAsk)
    {
        var state = await EnsureWorldBossStateAsync(actor);
        var bossId = reportAsk.BossId;
        var isCross = actor.Id.SectorId == 0;
        var bossKey = isCross ? $"cross:{bossId}" : $"s{actor.Id.SectorId}:{bossId}";
        var nowMillis = GameClock.Global.NowMillis;

        var bossDoc = new DbWorldBoss
        {
            BossKey = bossKey,
            BossId = bossId,
            SectorId = actor.Id.SectorId,
            Alive = false,
            NextRespawnAt = nowMillis + 120_000L,
            LastKillerName = reportAsk.KillerName
        };
        state.BossStates[bossKey] = bossDoc;
        await GameDb.Global.DbWorldBoss.ReplaceAsync(bossDoc);

        _playerMgrService.BroadcastOnline(isCross ? 0 : actor.Id.SectorId, new SystemMarqueePush
        {
            Content = $"全服捷报：勇士 [{reportAsk.KillerName}] 成功斩杀世界 Boss #{bossId}，满载稀世珍宝而归！",
            Priority = 2,
            SendTime = nowMillis
        });

        return new CenterWorldBossReportKilledAnswer { Ok = true };
    }
}
