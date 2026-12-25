using Center.Modules.Guild;
using Center.Modules.Guild.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>GuildActor 邮箱消息绑定器（按 GuildId 分片，高并发处理单公会内部捐献、科技升级、改公告、任免与来自 GuildMgrActor 的成员变更提交）</summary>
public sealed class GuildActorHandler : IActorHandler
{
    [Inject] private GuildService _guildService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<GuildActor, GuildActorId, GuildActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.GuildActor）高并发处理单公会每日捐献（无需阻塞在 GuildMgrActor）。
        actorGroup.ProtoRequestSpawn<CenterGuildDonateAsk, CenterGuildDonateAnswer>((guildActor, donateAsk, _) => _guildService.HandleGuildDonateAsync(guildActor, donateAsk));

        //功能：（Game.PlayerActor -> Center.GuildActor）高并发处理单公会科技升级（无需阻塞在 GuildMgrActor）。
        actorGroup.ProtoRequestSpawn<CenterGuildTechUpgradeAsk, CenterGuildTechUpgradeAnswer>((guildActor, techAsk, _) => _guildService.HandleGuildTechUpgradeAsync(guildActor, techAsk));

        //功能：（Game.PlayerActor -> Center.GuildActor）高并发处理单公会内部管理（4=任命职位、5=修改公告、6=转让会长）。
        actorGroup.ProtoRequestSpawn<CenterGuildManageAsk, CenterGuildManageAnswer>((guildActor, manageAsk, _) => _guildService.HandleGuildInternalManageAsync(guildActor, manageAsk));

        /*******************非玩家请求*******************/

        //功能：（Center.GuildMgrActor -> Center.GuildActor）初始化新建公会文档并落库。
        actorGroup.ProtoRequestSpawn<GuildCreateInitAsk, GuildCreateInitAnswer>((guildActor, createInitAsk, _) => _guildService.HandleGuildCreateInitAsync(guildActor, createInitAsk));

        //功能：（Center.GuildMgrActor -> Center.GuildActor）校验公会人数上限并加入新成员。
        actorGroup.ProtoRequestSpawn<GuildJoinMemberAsk, GuildJoinMemberAnswer>((guildActor, joinMemberAsk, _) => _guildService.HandleGuildJoinMemberAsync(guildActor, joinMemberAsk));

        //功能：（Center.GuildMgrActor -> Center.GuildActor）执行成员退会、会长顺延或公会解散。
        actorGroup.ProtoRequestSpawn<GuildLeaveMemberAsk, GuildLeaveMemberAnswer>((guildActor, leaveMemberAsk, _) => _guildService.HandleGuildLeaveMemberAsync(guildActor, leaveMemberAsk));

        //功能：（Center.GuildMgrActor -> Center.GuildActor）执行审批通过(1)、拒绝申请(2)或踢出成员(3)。
        actorGroup.ProtoRequestSpawn<GuildManageMembershipAsk, GuildManageMembershipAnswer>((guildActor, membershipAsk, _) => _guildService.HandleGuildManageMembershipAsync(guildActor, membershipAsk));

        //功能：（Center.GuildMgrActor -> Center.GuildActor）清理已入其他公会玩家在本公会的残留申请记录。
        actorGroup.ProtoRequestSpawn<GuildRemoveApplicantAsk, GuildRemoveApplicantAnswer>((guildActor, removeApplicantAsk, _) => _guildService.HandleGuildRemoveApplicantAsync(guildActor, removeApplicantAsk));

        //功能：（Center.GuildMgrActor -> Center.GuildActor）返回单个公会的最新摘要与可选完整详情快照。
        actorGroup.ProtoRequestSpawn<GuildSnapshotAsk, GuildSnapshotAnswer>((guildActor, snapshotAsk, _) => _guildService.HandleGuildSnapshotAsync(guildActor, snapshotAsk));
    }
}
