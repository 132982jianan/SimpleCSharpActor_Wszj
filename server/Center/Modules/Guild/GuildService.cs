using Center.Modules.Guild.Actor;
using Center.Modules.Guild.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Guild;

/*
功能：Center 公会领域对外唯一服务入口，负责向 GuildMgrActor 投递公会消息及承接邮箱回调。
*/
public sealed class GuildService : IService
{
    private const int FlushIntervalSeconds = 10;

    [Inject] private ActorManager _actorManager = null!;
    [Inject] private GuildManager _guildManager = null!;

    private CancellationTokenSource? _flushTimerCancellationSource;

    /*
    功能：（CenterStart -> Center.GuildService -> Center.GuildMgrActor）启动周期性公会脏数据批量刷盘定时任务。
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
                    _actorManager.BroadcastProto<GuildMgrActorId, GuildMgrActorState, GuildFlushAsk>(
                        new GuildFlushAsk { Force = false });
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
    功能：（CenterStart -> Center.GuildService -> Center.GuildMgrActor）优雅停服时取消定时任务并强制刷盘排空 GuildMgrActor。
    */
    public async Task OnShutdownAsync()
    {
        _flushTimerCancellationSource?.Cancel();
        await _actorManager.FinalizeProtoAsync<GuildMgrActorId, GuildMgrActorState, GuildShutdownAsk>(new GuildShutdownAsk());
    }

    /*
    功能：（CenterRpcImpl -> Center.GuildMgrActor）向 GuildMgrActor 发起查询公会列表 CallProtoAsync 请求。
    */
    public async Task<CenterGuildListAnswer> GuildListAsync(CenterGuildListAsk listAsk)
    {
        // 1. 投递公会列表查询请求至 GuildMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildListAsk, CenterGuildListAnswer>(
            GuildMgrActorId.Instance, listAsk);

        // 2. 兜底返回服务繁忙应答或查询结果
        return answer ?? new CenterGuildListAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.GuildMgrActor）向 GuildMgrActor 发起创建公会 CallProtoAsync 请求。
    */
    public async Task<CenterGuildCreateAnswer> GuildCreateAsync(CenterGuildCreateAsk createAsk)
    {
        // 1. 投递创建公会请求至 GuildMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildCreateAsk, CenterGuildCreateAnswer>(
            GuildMgrActorId.Instance, createAsk);

        // 2. 兜底返回服务繁忙应答或建会结果
        return answer ?? new CenterGuildCreateAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.GuildMgrActor）向 GuildMgrActor 发起加入公会 CallProtoAsync 请求。
    */
    public async Task<CenterGuildJoinAnswer> GuildJoinAsync(CenterGuildJoinAsk joinAsk)
    {
        // 1. 投递加入公会请求至 GuildMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildJoinAsk, CenterGuildJoinAnswer>(
            GuildMgrActorId.Instance, joinAsk);

        // 2. 兜底返回服务繁忙应答或入会结果
        return answer ?? new CenterGuildJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.GuildMgrActor）向 GuildMgrActor 发起退出或解散公会 CallProtoAsync 请求。
    */
    public async Task<CenterGuildLeaveAnswer> GuildLeaveAsync(CenterGuildLeaveAsk leaveAsk)
    {
        // 1. 投递退会或解散公会请求至 GuildMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildLeaveAsk, CenterGuildLeaveAnswer>(
            GuildMgrActorId.Instance, leaveAsk);

        // 2. 兜底返回服务繁忙应答或处理结果
        return answer ?? new CenterGuildLeaveAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.GuildMgrActor）向 GuildMgrActor 发起公会管理操作 CallProtoAsync 请求。
    */
    public async Task<CenterGuildManageAnswer> GuildManageAsync(CenterGuildManageAsk manageAsk)
    {
        // 1. 投递公会管理请求至 GuildMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildManageAsk, CenterGuildManageAnswer>(
            GuildMgrActorId.Instance, manageAsk);

        // 2. 兜底返回服务繁忙应答或管理结果
        return answer ?? new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.GuildMgrActor）向 GuildMgrActor 发起公会捐献 CallProtoAsync 请求。
    */
    public async Task<CenterGuildDonateAnswer> GuildDonateAsync(CenterGuildDonateAsk donateAsk)
    {
        // 1. 投递公会捐献请求至 GuildMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildDonateAsk, CenterGuildDonateAnswer>(
            GuildMgrActorId.Instance, donateAsk);

        // 2. 兜底返回服务繁忙应答或捐献结果
        return answer ?? new CenterGuildDonateAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.GuildMgrActor）向 GuildMgrActor 发起公会科技升级 CallProtoAsync 请求。
    */
    public async Task<CenterGuildTechUpgradeAnswer> GuildTechUpgradeAsync(CenterGuildTechUpgradeAsk techAsk)
    {
        // 1. 投递公会科技升级请求至 GuildMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildTechUpgradeAsk, CenterGuildTechUpgradeAnswer>(
            GuildMgrActorId.Instance, techAsk);

        // 2. 兜底返回服务繁忙应答或升级结果
        return answer ?? new CenterGuildTechUpgradeAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）受理公会列表查询消息，委托 GuildManager 串行读取本区服公会列表。
    */
    public Task<CenterGuildListAnswer> HandleGuildListAsync(GuildMgrActor actor, CenterGuildListAsk listAsk)
    {
        return _guildManager.HandleGuildListAsync(actor, listAsk);
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）受理创建公会消息，委托 GuildManager 执行串行建会。
    */
    public Task<CenterGuildCreateAnswer> HandleGuildCreateAsync(GuildMgrActor actor, CenterGuildCreateAsk createAsk)
    {
        return _guildManager.HandleGuildCreateAsync(actor, createAsk);
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）受理加入公会消息，委托 GuildManager 执行串行入会。
    */
    public Task<CenterGuildJoinAnswer> HandleGuildJoinAsync(GuildMgrActor actor, CenterGuildJoinAsk joinAsk)
    {
        return _guildManager.HandleGuildJoinAsync(actor, joinAsk);
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）受理退出或解散公会消息，委托 GuildManager 执行串行退会与会长顺延。
    */
    public Task<CenterGuildLeaveAnswer> HandleGuildLeaveAsync(GuildMgrActor actor, CenterGuildLeaveAsk leaveAsk)
    {
        return _guildManager.HandleGuildLeaveAsync(actor, leaveAsk);
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）受理公会管理消息，委托 GuildManager 执行踢人、改职、改公告或转让会长。
    */
    public Task<CenterGuildManageAnswer> HandleGuildManageAsync(GuildMgrActor actor, CenterGuildManageAsk manageAsk)
    {
        return _guildManager.HandleGuildManageAsync(actor, manageAsk);
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）受理公会捐献消息，委托 GuildManager 执行资金累计与自动升级。
    */
    public Task<CenterGuildDonateAnswer> HandleGuildDonateAsync(GuildMgrActor actor, CenterGuildDonateAsk donateAsk)
    {
        return _guildManager.HandleGuildDonateAsync(actor, donateAsk);
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）受理公会科技升级消息，委托 GuildManager 扣减公会资金并提升科技等级。
    */
    public Task<CenterGuildTechUpgradeAnswer> HandleGuildTechUpgradeAsync(GuildMgrActor actor, CenterGuildTechUpgradeAsk techAsk)
    {
        return _guildManager.HandleGuildTechUpgradeAsync(actor, techAsk);
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）受理周期刷盘消息，委托 GuildManager 批量落库脏公会。
    */
    public Task<GuildFlushAnswer> HandleGuildFlushAsync(GuildMgrActor guildMgrActor, GuildFlushAsk guildFlushAsk)
    {
        return _guildManager.HandleGuildFlushAsync(guildMgrActor, guildFlushAsk);
    }

    /*
    功能：（Center.GuildMgrActor 邮箱内）受理优雅停服消息，委托 GuildManager 强制落库后关闭 Actor。
    */
    public Task<GuildShutdownAnswer> HandleGuildShutdownAsync(GuildMgrActor guildMgrActor, GuildShutdownAsk guildShutdownAsk)
    {
        return _guildManager.HandleGuildShutdownAsync(guildMgrActor, guildShutdownAsk);
    }
}
