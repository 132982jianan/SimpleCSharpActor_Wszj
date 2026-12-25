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
 功能：Center 单公会领域对外唯一服务入口（仅管理 GuildActor(GuildId)），高并发处理捐献、科技升级、内部管理(4/5/6)以及来自 GuildMgrService 的底层公会变更提交。
 */
public sealed class GuildService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private GuildManager _guildManager = null!;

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

    /*
     功能：（CenterRpcImpl -> Center.GuildActor）通过玩家缓存无锁定位所属 GuildId，直连 GuildActor 高并发执行单公会内部管理（4=任命职位、5=修改公告、6=转让会长）。
     */
    public async Task<CenterGuildManageAnswer> GuildInternalManageAsync(CenterGuildManageAsk manageAsk)
    {
        var playerInfo = await _playerMgrService.GetPlayerInfoAsync(manageAsk.RoleId);
        var guildId = playerInfo?.GuildId ?? 0L;
        if (guildId <= 0L)
        {
            return new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "当前未加入公会" };
        }

        var answer = await _actorManager.CallProtoAsync<GuildActorId, GuildActorState, CenterGuildManageAsk, CenterGuildManageAnswer>(
            new GuildActorId(guildId),
            manageAsk);
        return answer ?? new CenterGuildManageAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "公会服务繁忙" };
    }

    /*
     功能：（Center.GuildMgrService -> Center.GuildActor）初始化新建公会文档并落库。
     */
    public Task<GuildCreateInitAnswer?> CreateGuildInitAsync(GuildCreateInitAsk createInitAsk)
    {
        return _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildCreateInitAsk, GuildCreateInitAnswer>(
            new GuildActorId(createInitAsk.GuildId),
            createInitAsk);
    }

    /*
     功能：（Center.GuildMgrService -> Center.GuildActor）向指定公会加入新成员。
     */
    public Task<GuildJoinMemberAnswer?> JoinGuildMemberAsync(long guildId, long roleId)
    {
        return _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildJoinMemberAsk, GuildJoinMemberAnswer>(
            new GuildActorId(guildId),
            new GuildJoinMemberAsk { RoleId = roleId });
    }

    /*
     功能：（Center.GuildMgrService -> Center.GuildActor）执行成员退会或公会解散。
     */
    public Task<GuildLeaveMemberAnswer?> LeaveGuildMemberAsync(long guildId, long roleId, bool dissolve)
    {
        return _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildLeaveMemberAsk, GuildLeaveMemberAnswer>(
            new GuildActorId(guildId),
            new GuildLeaveMemberAsk { RoleId = roleId, Dissolve = dissolve });
    }

    /*
     功能：（Center.GuildMgrService -> Center.GuildActor）执行审批通过(1)、拒绝申请(2)或踢人(3)。
     */
    public Task<GuildManageMembershipAnswer?> ManageGuildMembershipAsync(long guildId, long operatorRoleId, int actionType, long targetRoleId)
    {
        return _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildManageMembershipAsk, GuildManageMembershipAnswer>(
            new GuildActorId(guildId),
            new GuildManageMembershipAsk
            {
                OperatorRoleId = operatorRoleId,
                ActionType = actionType,
                TargetRoleId = targetRoleId
            });
    }

    /*
     功能：（Center.GuildMgrService -> Center.GuildActor）清理玩家在指定公会的残留入会申请。
     */
    public Task<GuildRemoveApplicantAnswer?> RemoveGuildApplicantAsync(long guildId, long roleId)
    {
        return _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildRemoveApplicantAsk, GuildRemoveApplicantAnswer>(
            new GuildActorId(guildId),
            new GuildRemoveApplicantAsk { RoleId = roleId });
    }

    /*
     功能：（Center.GuildMgrService -> Center.GuildActor）拉取单个公会的最新摘要与可选详情快照。
     */
    public Task<GuildSnapshotAnswer?> GetGuildSnapshotAsync(long guildId, bool includeDetail)
    {
        return _actorManager.CallProtoAsync<GuildActorId, GuildActorState, GuildSnapshotAsk, GuildSnapshotAnswer>(
            new GuildActorId(guildId),
            new GuildSnapshotAsk { IncludeDetail = includeDetail });
    }

    ////////// GuildActor 邮箱回调 //////////

    /*
     功能：（Center.GuildActor 邮箱内）受理公会捐献消息。
     */
    public Task<CenterGuildDonateAnswer> HandleGuildDonateAsync(GuildActor guildActor, CenterGuildDonateAsk donateAsk)
    {
        return _guildManager.HandleGuildDonateAsync(guildActor, donateAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理公会科技升级消息。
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
     功能：（Center.GuildActor 邮箱内）受理创会初始化消息。
     */
    public Task<GuildCreateInitAnswer> HandleGuildCreateInitAsync(GuildActor guildActor, GuildCreateInitAsk createInitAsk)
    {
        return _guildManager.HandleGuildCreateInitAsync(guildActor, createInitAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理加入成员消息。
     */
    public Task<GuildJoinMemberAnswer> HandleGuildJoinMemberAsync(GuildActor guildActor, GuildJoinMemberAsk joinMemberAsk)
    {
        return _guildManager.HandleGuildJoinMemberAsync(guildActor, joinMemberAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理退会或解散消息。
     */
    public Task<GuildLeaveMemberAnswer> HandleGuildLeaveMemberAsync(GuildActor guildActor, GuildLeaveMemberAsk leaveMemberAsk)
    {
        return _guildManager.HandleGuildLeaveMemberAsync(guildActor, leaveMemberAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理审批或踢人消息。
     */
    public Task<GuildManageMembershipAnswer> HandleGuildManageMembershipAsync(GuildActor guildActor, GuildManageMembershipAsk membershipAsk)
    {
        return _guildManager.HandleGuildManageMembershipAsync(guildActor, membershipAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理清理残留申请消息。
     */
    public Task<GuildRemoveApplicantAnswer> HandleGuildRemoveApplicantAsync(GuildActor guildActor, GuildRemoveApplicantAsk removeApplicantAsk)
    {
        return _guildManager.HandleGuildRemoveApplicantAsync(guildActor, removeApplicantAsk);
    }

    /*
     功能：（Center.GuildActor 邮箱内）受理公会快照查询消息。
     */
    public Task<GuildSnapshotAnswer> HandleGuildSnapshotAsync(GuildActor guildActor, GuildSnapshotAsk snapshotAsk)
    {
        return _guildManager.HandleGuildSnapshotAsync(guildActor, snapshotAsk);
    }
}
