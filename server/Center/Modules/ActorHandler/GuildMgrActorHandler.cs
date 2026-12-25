using Center.Modules.Guild;
using Center.Modules.Guild.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>GuildMgrActor 邮箱消息绑定器（单一职责：一个公会操作对应一对独立命令）</summary>
public sealed class GuildMgrActorHandler : IActorHandler
{
    [Inject] private GuildService _guildService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<GuildMgrActor, GuildMgrActorId, GuildMgrActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）查询本区服公会列表及本人所属公会详情。
        actorGroup.ProtoRequestSpawn<CenterGuildListAsk, CenterGuildListAnswer>((actor, listAsk, _) => _guildService.HandleGuildListAsync(actor, listAsk));

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）创建本区服新公会并写入公会榜。
        actorGroup.ProtoRequestSpawn<CenterGuildCreateAsk, CenterGuildCreateAnswer>((actor, createAsk, _) => _guildService.HandleGuildCreateAsync(actor, createAsk));

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）加入目标公会并广播成员变更。
        actorGroup.ProtoRequestSpawn<CenterGuildJoinAsk, CenterGuildJoinAnswer>((actor, joinAsk, _) => _guildService.HandleGuildJoinAsync(actor, joinAsk));

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）退出或解散当前所属公会。
        actorGroup.ProtoRequestSpawn<CenterGuildLeaveAsk, CenterGuildLeaveAnswer>((actor, leaveAsk, _) => _guildService.HandleGuildLeaveAsync(actor, leaveAsk));

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）执行踢人、改职、改公告与转让会长管理操作。
        actorGroup.ProtoRequestSpawn<CenterGuildManageAsk, CenterGuildManageAnswer>((actor, manageAsk, _) => _guildService.HandleGuildManageAsync(actor, manageAsk));

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）处理公会捐献、资金累计与自动升级。
        actorGroup.ProtoRequestSpawn<CenterGuildDonateAsk, CenterGuildDonateAnswer>((actor, donateAsk, _) => _guildService.HandleGuildDonateAsync(actor, donateAsk));

        //功能：（Game.PlayerActor -> Center.GuildMgrActor）消耗公会资金升级公会科技。
        actorGroup.ProtoRequestSpawn<CenterGuildTechUpgradeAsk, CenterGuildTechUpgradeAnswer>((actor, techAsk, _) => _guildService.HandleGuildTechUpgradeAsync(actor, techAsk));

        /*******************非玩家请求*******************/

        //功能：（Center.GuildService 定时任务 -> Center.GuildMgrActor）将脏公会文档批量异步刷盘。
        actorGroup.ProtoRequest<GuildFlushAsk, GuildFlushAnswer>(_guildService.HandleGuildFlushAsync);

        //功能：（Center.GuildService 优雅停服 -> Center.GuildMgrActor）强制刷盘全部脏公会并关闭 Actor。
        actorGroup.ProtoRequest<GuildShutdownAsk, GuildShutdownAnswer>(_guildService.HandleGuildShutdownAsync);
    }
}
