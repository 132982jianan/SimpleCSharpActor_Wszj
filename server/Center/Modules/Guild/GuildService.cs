using Center.Modules.Cache.CenterPlayerInfo;
using Center.Modules.Guild.Actor;
using Center.Modules.Guild.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Guild;

/*
 功能：Center 公会领域对外唯一服务入口，采用两层 Actor 分流：
 1. 捐献、科技升级、任免职位(4)、修改公告(5)、转让会长(6) 等单公会内部操作直连 GuildActor(GuildId) 高并发执行；
 2. 列表、创会、入会、退会/解散、审批通过(1)/拒绝(2)/踢人(3) 等涉及区服索引、人数上限与防多人并发同意的操作串行进入 GuildMgrActor(SectorId)。
 */
public sealed class GuildService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private GuildManager _guildManager = null!;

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
     功能：（CenterRpcImpl -> Center.GuildActor / Center.GuildMgrActor）按操作类型分流：任免(4)/改公告(5)/转让会长(6)直连 GuildActor 高并发执行，审批(1/2)/踢人(3)串行进入 GuildMgrActor。
     */
    public async Task<CenterGuildManageAnswer> GuildManageAsync(CenterGuildManageAsk manageAsk)
    {
        var actionType = manageAsk.Req?.ActionType ?? 0;
        if (actionType is 4 or 5 or 6)
        {
            var playerInfo = await _playerMgrService.GetPlayerInfoAsync(manageAsk.RoleId);
            var guildId = playerInfo?.GuildId ?? 0L;
            if (guildId <= 0L)
            {
                return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
            }

            var internalAnswer = await _actorManager.CallProtoAsync<GuildActorId, GuildActorState, CenterGuildManageAsk, CenterGuildManageAnswer>(
                new GuildActorId(guildId),
                manageAsk);
            return internalAnswer ?? new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
        }

        var sectorId = Math.Max(1, manageAsk.SectorId);
        var membershipAnswer = await _actorManager.CallProtoAsync<GuildMgrActorId, GuildMgrActorState, CenterGuildManageAsk, CenterGuildManageAnswer>(
            new GuildMgrActorId(sectorId),
            manageAsk);
        return membershipAnswer ?? new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
     功能：（CenterRpcImpl -> Center.GuildActor）通过玩家缓存无锁定位所属 GuildId，直连 GuildActor 高并发执行公会捐献。
     */
    public async Task<CenterGuildDonateAnswer> GuildDonateAsync(CenterGuildDonateAsk donateAsk)
    {
        var playerInfo = await _playerMgrService.GetPlayerInfoAsync(donateAsk.RoleId);
        var guildId = playerInfo?.GuildId ?? 0L;
        if (guildId <= 0L)
        {
            return new CenterGuildDonateAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }

        var answer = await _actorManager.CallProtoAsync<GuildActorId, GuildActorState, CenterGuildDonateAsk, CenterGuildDonateAnswer>(
            new GuildActorId(guildId),
            donateAsk);
        return answer ?? new CenterGuildDonateAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
     功能：（CenterRpcImpl -> Center.GuildActor）通过玩家缓存无锁定位所属 GuildId，直连 GuildActor 高并发执行公会科技升级。
     */
    public async Task<CenterGuildTechUpgradeAnswer> GuildTechUpgradeAsync(CenterGuildTechUpgradeAsk techAsk)
    {
        var playerInfo = await _playerMgrService.GetPlayerInfoAsync(techAsk.RoleId);
        var guildId = playerInfo?.GuildId ?? 0L;
        if (guildId <= 0L)
        {
            return new CenterGuildTechUpgradeAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }

        var answer = await _actorManager.CallProtoAsync<GuildActorId, GuildActorState, CenterGuildTechUpgradeAsk, CenterGuildTechUpgradeAnswer>(
            new GuildActorId(guildId),
            techAsk);
        return answer ?? new CenterGuildTechUpgradeAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    ////////// GuildMgrActor 邮箱回调 //////////

    /*
     功能：（Center.GuildMgrActor 邮箱内）受理公会列表查询消息，并发汇总各 GuildActor 最新快照。
     */
    public Task<CenterGuildListAnswer> HandleGuildListAsync(GuildMgrActor guildMgrActor, CenterGuildListAsk listAsk)
    {
        return _guildManager.HandleGuildListAsync(guildMgrActor, listAsk);
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）受理创建公会消息，串行校验唯一性后协调 GuildActor 建会。
     */
    public Task<CenterGuildCreateAnswer> HandleGuildCreateAsync(GuildMgrActor guildMgrActor, CenterGuildCreateAsk createAsk)
    {
        return _guildManager.HandleGuildCreateAsync(guildMgrActor, createAsk);
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）受理加入公会消息，串行校验归属与人数上限后协调 GuildActor 入会。
     */
    public Task<CenterGuildJoinAnswer> HandleGuildJoinAsync(GuildMgrActor guildMgrActor, CenterGuildJoinAsk joinAsk)
    {
        return _guildManager.HandleGuildJoinAsync(guildMgrActor, joinAsk);
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）受理退出或解散公会消息，串行协调 GuildActor 更新并清理路由索引。
     */
    public Task<CenterGuildLeaveAnswer> HandleGuildLeaveAsync(GuildMgrActor guildMgrActor, CenterGuildLeaveAsk leaveAsk)
    {
        return _guildManager.HandleGuildLeaveAsync(guildMgrActor, leaveAsk);
    }

    /*
     功能：（Center.GuildMgrActor 邮箱内）受理跨公会敏感管理消息（审批通过/拒绝申请/踢人）。
     */
    public Task<CenterGuildManageAnswer> HandleGuildMembershipManageAsync(GuildMgrActor guildMgrActor, CenterGuildManageAsk manageAsk)
    {
        return _guildManager.HandleGuildMembershipManageAsync(guildMgrActor, manageAsk);
    }

    ////////// GuildActor 邮箱回调 //////////

    /*
     功能：（Center.GuildActor 邮箱内）受理公会捐献消息，高并发累加公会资金与贡献并落库。
     */
    public Task<CenterGuildDonateAnswer> HandleGuildDonateAsync(GuildActor guildActor, CenterGuildDonateAsk donateAsk)
    {
        return _guildManager.HandleGuildDonateAsync(guildActor, donateAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理公会科技升级消息，高并发扣费升级并落库。
     */
    public Task<CenterGuildTechUpgradeAnswer> HandleGuildTechUpgradeAsync(GuildActor guildActor, CenterGuildTechUpgradeAsk techAsk)
    {
        return _guildManager.HandleGuildTechUpgradeAsync(guildActor, techAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理单公会内部管理消息（任免职位、修改公告、转让会长）。
     */
    public Task<CenterGuildManageAnswer> HandleGuildInternalManageAsync(GuildActor guildActor, CenterGuildManageAsk manageAsk)
    {
        return _guildManager.HandleGuildInternalManageAsync(guildActor, manageAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理 GuildMgrActor 下发的创会初始化消息，创建并落库 DbGuild。
     */
    public Task<GuildCreateInitAnswer> HandleGuildCreateInitAsync(GuildActor guildActor, GuildCreateInitAsk createInitAsk)
    {
        return _guildManager.HandleGuildCreateInitAsync(guildActor, createInitAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理 GuildMgrActor 下发的加入成员消息，校验上限后落库并广播。
     */
    public Task<GuildJoinMemberAnswer> HandleGuildJoinMemberAsync(GuildActor guildActor, GuildJoinMemberAsk joinMemberAsk)
    {
        return _guildManager.HandleGuildJoinMemberAsync(guildActor, joinMemberAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理 GuildMgrActor 下发的退会或解散消息，更新或删库并广播。
     */
    public Task<GuildLeaveMemberAnswer> HandleGuildLeaveMemberAsync(GuildActor guildActor, GuildLeaveMemberAsk leaveMemberAsk)
    {
        return _guildManager.HandleGuildLeaveMemberAsync(guildActor, leaveMemberAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理 GuildMgrActor 下发的审批或踢人消息，更新成员集合并广播。
     */
    public Task<GuildManageMembershipAnswer> HandleGuildManageMembershipAsync(GuildActor guildActor, GuildManageMembershipAsk membershipAsk)
    {
        return _guildManager.HandleGuildManageMembershipAsync(guildActor, membershipAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理 GuildMgrActor 下发的清理残留申请消息。
     */
    public Task<GuildRemoveApplicantAnswer> HandleGuildRemoveApplicantAsync(GuildActor guildActor, GuildRemoveApplicantAsk removeApplicantAsk)
    {
        return _guildManager.HandleGuildRemoveApplicantAsync(guildActor, removeApplicantAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理 GuildMgrActor 下发的公会快照拉取消息。
     */
    public Task<GuildSnapshotAnswer> HandleGuildSnapshotAsync(GuildActor guildActor, GuildSnapshotAsk snapshotAsk)
    {
        return _guildManager.HandleGuildSnapshotAsync(guildActor, snapshotAsk);
    }
}
