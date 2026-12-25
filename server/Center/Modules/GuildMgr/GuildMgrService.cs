using Center.Modules.GuildMgr.Actor;
using Center.Modules.GuildMgr.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.GuildMgr;

/*
 功能：Center 按区服分片的公会管理中枢对外唯一服务入口（仅管理 GuildMgrActor(SectorId)），串行调度创会、入会、退会解散、审批/踢人与列表查询。
 */
public sealed class GuildMgrService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private GuildMgrManager _guildMgrManager = null!;

    /*
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起查询公会列表请求。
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
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起串行创建公会请求。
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
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起串行加入公会请求。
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
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起串行退会或解散公会请求。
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
     功能：（CenterRpcImpl -> Center.GuildMgrActor）向目标区服 GuildMgrActor 发起跨公会敏感管理请求（1=审批通过、2=拒绝申请、3=踢人）。
     */
    public async Task<CenterGuildManageAnswer> GuildMembershipManageAsync(CenterGuildManageAsk manageAsk)
    {
        var sectorId = Math.Max(1, manageAsk.SectorId);
        var answer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildManageAsk, CenterGuildManageAnswer>(
            new GuildMgrActorId(sectorId),
            manageAsk);
        return answer ?? new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）受理公会列表查询消息。
     */
    public Task<CenterGuildListAnswer> HandleGuildListAsync(GuildMgrActor guildMgrActor, CenterGuildListAsk listAsk)
    {
        return _guildMgrManager.HandleGuildListAsync(guildMgrActor, listAsk);
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）受理创建公会消息。
     */
    public Task<CenterGuildCreateAnswer> HandleGuildCreateAsync(GuildMgrActor guildMgrActor, CenterGuildCreateAsk createAsk)
    {
        return _guildMgrManager.HandleGuildCreateAsync(guildMgrActor, createAsk);
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）受理加入公会消息。
     */
    public Task<CenterGuildJoinAnswer> HandleGuildJoinAsync(GuildMgrActor guildMgrActor, CenterGuildJoinAsk joinAsk)
    {
        return _guildMgrManager.HandleGuildJoinAsync(guildMgrActor, joinAsk);
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）受理退出或解散公会消息。
     */
    public Task<CenterGuildLeaveAnswer> HandleGuildLeaveAsync(GuildMgrActor guildMgrActor, CenterGuildLeaveAsk leaveAsk)
    {
        return _guildMgrManager.HandleGuildLeaveAsync(guildMgrActor, leaveAsk);
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）受理审批通过/拒绝申请/踢人消息。
     */
    public Task<CenterGuildManageAnswer> HandleGuildMembershipManageAsync(GuildMgrActor guildMgrActor, CenterGuildManageAsk manageAsk)
    {
        return _guildMgrManager.HandleGuildMembershipManageAsync(guildMgrActor, manageAsk);
    }
}
