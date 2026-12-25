using Center.Modules.GuildMgr;
using Center.Modules.GuildMgr.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>GuildMgrActor 邮箱消息绑定器（按区服分片，仅串行协调创会、入会、退会解散、审批踢人与列表汇总，防止多人/多公会并发同意）</summary>
public sealed class GuildMgrActorHandler : IActorHandler
{
    [Inject] private GuildMgrService _guildMgrService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<GuildMgrActor, GuildMgrActorId, GuildMgrActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）查询本区服公会列表及本人所属公会详情。
        actorGroup.ProtoRequestSpawn<CenterGuildListAsk, CenterGuildListAnswer>((guildMgrActor, listAsk, _) => _guildMgrService.HandleGuildListAsync(guildMgrActor, listAsk));

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）串行校验公会名唯一性与未入会状态，协调新建 GuildActor 创会。
        actorGroup.ProtoRequestSpawn<CenterGuildCreateAsk, CenterGuildCreateAnswer>((guildMgrActor, createAsk, _) => _guildMgrService.HandleGuildCreateAsync(guildMgrActor, createAsk));

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）串行校验未入会与人数上限，协调目标 GuildActor 加入成员。
        actorGroup.ProtoRequestSpawn<CenterGuildJoinAsk, CenterGuildJoinAnswer>((guildMgrActor, joinAsk, _) => _guildMgrService.HandleGuildJoinAsync(guildMgrActor, joinAsk));

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）串行协调成员退会、会长顺延或解散公会并清理索引。
        actorGroup.ProtoRequestSpawn<CenterGuildLeaveAsk, CenterGuildLeaveAnswer>((guildMgrActor, leaveAsk, _) => _guildMgrService.HandleGuildLeaveAsync(guildMgrActor, leaveAsk));

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）串行协调跨公会敏感管理操作（1=审批通过、2=拒绝申请、3=踢出成员）。
        actorGroup.ProtoRequestSpawn<CenterGuildManageAsk, CenterGuildManageAnswer>((guildMgrActor, manageAsk, _) => _guildMgrService.HandleGuildMembershipManageAsync(guildMgrActor, manageAsk));

        /*******************非玩家请求*******************/
    }
}
