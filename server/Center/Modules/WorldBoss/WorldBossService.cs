using Center.Modules.WorldBoss.Actor;
using Center.Modules.WorldBoss.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.WorldBoss;

/*
功能：Center 世界 Boss 调度对外唯一服务入口，负责向 WorldBossActor 投递查询与击杀上报消息及承接邮箱回调。
*/
public sealed class WorldBossService : IService
{
    private const int FlushIntervalSeconds = 10;

    [Inject] private ActorManager _actorManager = null!;
    [Inject] private WorldBossManager _worldBossManager = null!;

    private CancellationTokenSource? _flushTimerCancellationSource;

    /*
    功能：（CenterStart -> Center.WorldBossService -> Center.WorldBossActor）启动周期性世界 Boss 脏数据批量刷盘定时任务。
    */
    public Task OnAfterInitAsync()
    {
        _flushTimerCancellationSource = new CancellationTokenSource();
        var cancellationToken = _flushTimerCancellationSource.Token;

        _ = Task.Run(async () =>
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(FlushIntervalSeconds), cancellationToken);
                    _actorManager.BroadcastProto<WorldBossActorId, WorldBossActorState, WorldBossFlushAsk>(
                        new WorldBossFlushAsk { Force = false });
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }, cancellationToken);
        return Task.CompletedTask;
    }

    /*
    功能：（CenterStart -> Center.WorldBossService -> Center.WorldBossActor）优雅停服时取消定时任务并强制刷盘排空 WorldBossActor。
    */
    public async Task OnShutdownAsync()
    {
        _flushTimerCancellationSource?.Cancel();
        await _actorManager.FinalizeProtoAsync<WorldBossActorId, WorldBossActorState, WorldBossShutdownAsk>(new WorldBossShutdownAsk());
    }

    /*
    功能：（CenterRpcImpl -> Center.WorldBossActor）向 WorldBossActor 发起世界 Boss 状态列表查询 CallProtoAsync 请求。
    */
    public async Task<CenterWorldBossListAnswer> WorldBossListAsync(CenterWorldBossListAsk listAsk)
    {
        // 1. 投递世界 Boss 列表查询请求至 WorldBossActor 邮箱
        var answer = await _actorManager.CallProtoAsync<WorldBossActorId, WorldBossActorState, CenterWorldBossListAsk, CenterWorldBossListAnswer>(
            WorldBossActorId.Instance, listAsk);

        // 2. 兜底返回服务繁忙应答或排期列表
        return answer ?? new CenterWorldBossListAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy };
    }

    /*
    功能：（CenterRpcImpl -> Center.WorldBossActor）向 WorldBossActor 发起世界 Boss 击杀上报 CallProtoAsync 请求。
    */
    public async Task<CenterWorldBossReportKilledAnswer> WorldBossReportKilledAsync(CenterWorldBossReportKilledAsk reportAsk)
    {
        // 1. 投递世界 Boss 击杀上报请求至 WorldBossActor 邮箱
        var answer = await _actorManager.CallProtoAsync<WorldBossActorId, WorldBossActorState, CenterWorldBossReportKilledAsk, CenterWorldBossReportKilledAnswer>(
            WorldBossActorId.Instance, reportAsk);

        // 2. 兜底返回失败应答或确认结果
        return answer ?? new CenterWorldBossReportKilledAnswer { Ok = false };
    }

    /*
    功能：（Center.WorldBossActor 邮箱内）受理世界 Boss 列表查询消息，委托 WorldBossManager 结合配置表与状态表组装排期列表。
    */
    public Task<CenterWorldBossListAnswer> HandleWorldBossListAsync(WorldBossActor actor, CenterWorldBossListAsk listAsk)
    {
        return _worldBossManager.HandleWorldBossListAsync(actor, listAsk);
    }

    /*
    功能：（Center.WorldBossActor 邮箱内）受理世界 Boss 击杀上报消息，委托 WorldBossManager 记录复活排期并广播全服捷报。
    */
    public Task<CenterWorldBossReportKilledAnswer> HandleWorldBossReportKilledAsync(WorldBossActor actor, CenterWorldBossReportKilledAsk reportAsk)
    {
        return _worldBossManager.HandleWorldBossReportKilledAsync(actor, reportAsk);
    }

    /*
    功能：（Center.WorldBossActor 邮箱内）受理周期刷盘消息，委托 WorldBossManager 批量落库脏世界 Boss 状态。
    */
    public Task<WorldBossFlushAnswer> HandleWorldBossFlushAsync(WorldBossActor worldBossActor, WorldBossFlushAsk worldBossFlushAsk)
    {
        return _worldBossManager.HandleWorldBossFlushAsync(worldBossActor, worldBossFlushAsk);
    }

    /*
    功能：（Center.WorldBossActor 邮箱内）受理优雅停服消息，委托 WorldBossManager 强制落库后关闭 Actor。
    */
    public Task<WorldBossShutdownAnswer> HandleWorldBossShutdownAsync(WorldBossActor worldBossActor, WorldBossShutdownAsk worldBossShutdownAsk)
    {
        return _worldBossManager.HandleWorldBossShutdownAsync(worldBossActor, worldBossShutdownAsk);
    }
}
