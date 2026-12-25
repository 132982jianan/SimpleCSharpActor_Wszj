using Center.Modules.WorldBoss.Actor;
using Center.Modules.WorldBoss.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.WorldBoss;

/*
 功能：Center 世界 Boss 调度对外唯一服务入口，按区服/跨服分片并发查询 WorldBossActor(0) 与 WorldBossActor(sectorId)。
 */
public sealed class WorldBossService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private WorldBossManager _worldBossManager = null!;

    /*
     功能：（CenterRpcImpl -> 多个 Center.WorldBossActor）并发查询跨服(0)与本区服(sectorId)世界 Boss 状态并合并返回。
     */
    public async Task<CenterWorldBossListAnswer> WorldBossListAsync(CenterWorldBossListAsk listAsk)
    {
        var sectorId = Math.Max(1, listAsk.SectorId);
        var crossTask = _actorManager.CallProtoAsync<WorldBossActorId, WorldBossActorState, CenterWorldBossListAsk, CenterWorldBossListAnswer>(
            new WorldBossActorId(0),
            listAsk);
        var sectorTask = _actorManager.CallProtoAsync<WorldBossActorId, WorldBossActorState, CenterWorldBossListAsk, CenterWorldBossListAnswer>(
            new WorldBossActorId(sectorId),
            listAsk);

        await Task.WhenAll(crossTask, sectorTask);
        var crossAnswer = crossTask.Result;
        var sectorAnswer = sectorTask.Result;
        if (crossAnswer is null && sectorAnswer is null)
        {
            return new CenterWorldBossListAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy };
        }

        var mergedResp = new WorldBossListResp { Code = ErrorCode.ErrOk };
        if (crossAnswer is { Ok: true, Resp: not null })
        {
            mergedResp.Bosses.AddRange(crossAnswer.Resp.Bosses);
        }
        if (sectorAnswer is { Ok: true, Resp: not null })
        {
            mergedResp.Bosses.AddRange(sectorAnswer.Resp.Bosses);
        }

        return new CenterWorldBossListAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = mergedResp
        };
    }

    /*
     功能：（CenterRpcImpl -> Center.WorldBossActor）向对应跨服(0)或区服(sectorId) WorldBossActor 发起击杀上报请求。
     */
    public async Task<CenterWorldBossReportKilledAnswer> WorldBossReportKilledAsync(CenterWorldBossReportKilledAsk reportAsk)
    {
        var shardSectorId = Math.Max(0, reportAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<WorldBossActorId, WorldBossActorState, CenterWorldBossReportKilledAsk, CenterWorldBossReportKilledAnswer>(
            new WorldBossActorId(shardSectorId),
            reportAsk);
        return answer ?? new CenterWorldBossReportKilledAnswer { Ok = false };
    }

    /*
     功能：（Center.WorldBossActor 邮箱内）受理世界 Boss 列表查询消息，委托 WorldBossManager 组装当前分片排期列表。
     */
    public Task<CenterWorldBossListAnswer> HandleWorldBossListAsync(WorldBossActor actor, CenterWorldBossListAsk listAsk)
    {
        return _worldBossManager.HandleWorldBossListAsync(actor, listAsk);
    }

    /*
     功能：（Center.WorldBossActor 邮箱内）受理世界 Boss 击杀上报消息，委托 WorldBossManager 记录复活排期并广播捷报。
     */
    public Task<CenterWorldBossReportKilledAnswer> HandleWorldBossReportKilledAsync(WorldBossActor actor, CenterWorldBossReportKilledAsk reportAsk)
    {
        return _worldBossManager.HandleWorldBossReportKilledAsync(actor, reportAsk);
    }
}
