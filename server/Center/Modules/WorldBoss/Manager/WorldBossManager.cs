using Center.Modules.Player;
using Center.Modules.WorldBoss.Actor;
using Common.Db;
using Common.Di;
using Common.Modules.Config;
using Common.Mongo;
using Common.Time;
using MongoDB.Driver;
using Proto;
using Rpc;
using Serilog;

namespace Center.Modules.WorldBoss.Manager;

/*
功能：Center 世界 Boss 状态排期与击杀跑马灯公告管理器，运行于 WorldBossActor 邮箱上下文。
*/
public sealed class WorldBossManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;

    /*
    功能：（Center.WorldBossActor 邮箱内）首次访问时从 MongoDB 懒加载全部世界 Boss 状态与复活排期至 Actor 内存态。
    */
    private static async Task EnsureLoadedAsync(WorldBossActorState state)
    {
        // 1. 已加载则直接返回，避免重复读库
        if (state.LoadedFromDb)
        {
            return;
        }

        // 2. 全量拉取世界 Boss 状态文档并写入内存字典
        var docs = await GameDb.Global.DbWorldBoss.Raw.Find(Builders<DbWorldBoss>.Filter.Empty).ToListAsync();
        foreach (var doc in docs)
        {
            state.BossStates[doc.BossKey] = doc;
        }

        // 3. 标记状态表已初始化完成
        state.LoadedFromDb = true;
    }

    /*
    功能：（Center.WorldBossActor 邮箱内）懒加载世界 Boss 状态，结合配置表计算跨服及本服各 Boss 存活态与下次刷新时间并返回。
    */
    public async Task<CenterWorldBossListAnswer> HandleWorldBossListAsync(WorldBossActor actor, CenterWorldBossListAsk listAsk)
    {
        // 1. 获取并懒加载 WorldBossActor 内存态
        var state = actor.StateOrInsert(() => new WorldBossActorState());
        await EnsureLoadedAsync(state);

        // 2. 遍历配置表中所有世界 Boss（DungeonType == 6），结合跨服/本服维度键计算实时存活态
        var nowMillis = GameClock.Global.NowMillis;
        var response = new WorldBossListResp { Code = ErrorCode.ErrOk };
        var worldBossDungeons = _mmoConfigModule.Tables.TbDungeonConfig.DataList.Where(item => item.DungeonType == 6);

        foreach (var dungeonConfig in worldBossDungeons)
        {
            var bossKey = dungeonConfig.IsCross ? $"cross:{dungeonConfig.DungeonId}" : $"s{listAsk.SectorId}:{dungeonConfig.DungeonId}";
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

        // 3. 封装成功应答返回上游
        return new CenterWorldBossListAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
    功能：（Center.WorldBossActor 邮箱内 -> Center.CenterPlayerMgrService）记录世界 Boss 击杀与复活时间落库，并向全服或本服广播击杀跑马灯公告。
    */
    public async Task<CenterWorldBossReportKilledAnswer> HandleWorldBossReportKilledAsync(WorldBossActor actor, CenterWorldBossReportKilledAsk reportAsk)
    {
        // 1. 获取并懒加载 WorldBossActor 内存态
        var state = actor.StateOrInsert(() => new WorldBossActorState());
        await EnsureLoadedAsync(state);

        // 2. 构造世界 Boss 击杀状态与 120 秒后的下次复活排期，更新内存态并持久化落库
        var bossId = reportAsk.BossId;
        var isCross = reportAsk.SectorId == 0;
        var bossKey = isCross ? $"cross:{bossId}" : $"s{reportAsk.SectorId}:{bossId}";
        var nowMillis = GameClock.Global.NowMillis;

        var bossDoc = new DbWorldBoss
        {
            BossKey = bossKey,
            BossId = bossId,
            SectorId = reportAsk.SectorId,
            Alive = false,
            NextRespawnAt = nowMillis + 120_000L,
            LastKillerName = reportAsk.KillerName
        };
        state.BossStates[bossKey] = bossDoc;
        state.DirtyBossKeys.Add(bossKey);

        // 3. 按跨服或本服范围向在线玩家广播击杀跑马灯捷报并返回确认应答
        _playerMgrService.BroadcastOnline(isCross ? 0 : reportAsk.SectorId, new SystemMarqueePush
        {
            Content = $"全服捷报：勇士 [{reportAsk.KillerName}] 成功斩杀世界 Boss #{bossId}，满载稀世珍宝而归！",
            Priority = 2,
            SendTime = nowMillis
        });

        return new CenterWorldBossReportKilledAnswer { Ok = true };
    }

    /*
    功能：（Center.WorldBossService 定时任务 -> Center.WorldBossActor）周期将脏世界 Boss 状态批量异步刷盘。
    */
    public async Task<WorldBossFlushAnswer> HandleWorldBossFlushAsync(WorldBossActor worldBossActor, WorldBossFlushAsk worldBossFlushAsk)
    {
        if (worldBossActor.HasState())
        {
            await FlushDirtyToDbAsync(worldBossActor.MustState());
        }
        return new WorldBossFlushAnswer { Ok = true };
    }

    /*
    功能：（Center 优雅停服 -> Center.WorldBossActor）强制将全部脏世界 Boss 状态刷盘后关闭 Actor。
    */
    public async Task<WorldBossShutdownAnswer> HandleWorldBossShutdownAsync(WorldBossActor worldBossActor, WorldBossShutdownAsk worldBossShutdownAsk)
    {
        if (worldBossActor.HasState())
        {
            await FlushDirtyToDbAsync(worldBossActor.MustState());
        }
        worldBossActor.Close();
        return new WorldBossShutdownAnswer { Ok = true };
    }

    /*
    功能：（Center.WorldBossActor 邮箱内 -> MongoDB）将所有脏世界 Boss 状态文档合并为单次 BulkWrite 异步刷盘。
    */
    private static async Task FlushDirtyToDbAsync(WorldBossActorState worldBossState)
    {
        if (worldBossState.DirtyBossKeys.Count == 0)
        {
            return;
        }

        var writeModels = new List<WriteModel<DbWorldBoss>>(worldBossState.DirtyBossKeys.Count);
        foreach (var dirtyBossKey in worldBossState.DirtyBossKeys)
        {
            if (worldBossState.BossStates.TryGetValue(dirtyBossKey, out var dbWorldBoss))
            {
                var filterDefinition = Builders<DbWorldBoss>.Filter.Eq(item => item.BossKey, dirtyBossKey);
                writeModels.Add(new ReplaceOneModel<DbWorldBoss>(filterDefinition, dbWorldBoss) { IsUpsert = true });
            }
        }

        try
        {
            if (writeModels.Count > 0)
            {
                await GameDb.Global.DbWorldBoss.Raw.BulkWriteAsync(writeModels, new BulkWriteOptions { IsOrdered = false });
            }
            worldBossState.DirtyBossKeys.Clear();
        }
        catch (Exception exception)
        {
            Log.Error(exception, "WorldBossActor 批量刷盘失败，保留脏标记等待重试 (dirtyCount={DirtyCount})", worldBossState.DirtyBossKeys.Count);
        }
    }
}
