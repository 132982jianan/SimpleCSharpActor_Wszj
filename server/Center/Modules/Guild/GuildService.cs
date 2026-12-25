using Center.Modules.Guild.Actor;
using Center.Modules.Guild.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Guild;

/*
 功能：Center 按区服分片的公会领域对外唯一服务入口，负责向对应区服 GuildMgrActor 投递公会消息及承接邮箱回调。
 */
public sealed class GuildService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private GuildManager _guildManager = null!;

    /*
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起查询公会列表 CallProtoAsync 请求。
     */
    public async Task<CenterGuildListAnswer> GuildListAsync(CenterGuildListAsk listAsk)
    {
        var sectorId = Math.Max(1, listAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildListAsk, CenterGuildListAnswer>(
            new GuildMgrActorId(sectorId),
            listAsk);
        return answer ?? new CenterGuildListAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起创建公会 CallProtoAsync 请求。
     */
    public async Task<CenterGuildCreateAnswer> GuildCreateAsync(CenterGuildCreateAsk createAsk)
    {
        var sectorId = Math.Max(1, createAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildCreateAsk, CenterGuildCreateAnswer>(
            new GuildMgrActorId(sectorId),
            createAsk);
        return answer ?? new CenterGuildCreateAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起加入公会 CallProtoAsync 请求。
     */
    public async Task<CenterGuildJoinAnswer> GuildJoinAsync(CenterGuildJoinAsk joinAsk)
    {
        var sectorId = Math.Max(1, joinAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildJoinAsk, CenterGuildJoinAnswer>(
            new GuildMgrActorId(sectorId),
            joinAsk);
        return answer ?? new CenterGuildJoinAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起退出或解散公会 CallProtoAsync 请求。
     */
    public async Task<CenterGuildLeaveAnswer> GuildLeaveAsync(CenterGuildLeaveAsk leaveAsk)
    {
        var sectorId = Math.Max(1, leaveAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildLeaveAsk, CenterGuildLeaveAnswer>(
            new GuildMgrActorId(sectorId),
            leaveAsk);
        return answer ?? new CenterGuildLeaveAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起公会管理操作 CallProtoAsync 请求。
     */
    public async Task<CenterGuildManageAnswer> GuildManageAsync(CenterGuildManageAsk manageAsk)
    {
        var sectorId = Math.Max(1, manageAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildManageAsk, CenterGuildManageAnswer>(
            new GuildMgrActorId(sectorId),
            manageAsk);
        return answer ?? new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起公会捐献 CallProtoAsync 请求。
     */
    public async Task<CenterGuildDonateAnswer> GuildDonateAsync(CenterGuildDonateAsk donateAsk)
    {
        var sectorId = Math.Max(1, donateAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildDonateAsk, CenterGuildDonateAnswer>(
            new GuildMgrActorId(sectorId),
            donateAsk);
        return answer ?? new CenterGuildDonateAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起公会科技升级 CallProtoAsync 请求。
     */
    public async Task<CenterGuildTechUpgradeAnswer> GuildTechUpgradeAsync(CenterGuildTechUpgradeAsk techAsk)
    {
        var sectorId = Math.Max(1, techAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildTechUpgradeAsk, CenterGuildTechUpgradeAnswer>(
            new GuildMgrActorId(sectorId),
            techAsk);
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
}
