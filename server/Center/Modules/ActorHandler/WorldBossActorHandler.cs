using Center.Modules.WorldBoss;
using Center.Modules.WorldBoss.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>WorldBossActor 邮箱消息绑定器（单一职责：状态查询与击杀上报各自独立命令）</summary>
public sealed class WorldBossActorHandler : IActorHandler
{
    [Inject] private WorldBossService _worldBossService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<WorldBossActor, WorldBossActorId, WorldBossActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.WorldBossActor）查询本服与跨服世界 Boss 刷新存活状态。
        actorGroup.ProtoRequestSpawn<CenterWorldBossListAsk, CenterWorldBossListAnswer>((actor, listAsk, _) => _worldBossService.HandleWorldBossListAsync(actor, listAsk));

        /*******************非玩家请求*******************/

        //功能：（Game.MapActor -> Center.WorldBossActor）登记世界 Boss 击杀记录并广播全服捷报跑马灯。
        actorGroup.ProtoRequestSpawn<CenterWorldBossReportKilledAsk, CenterWorldBossReportKilledAnswer>((actor, reportAsk, _) => _worldBossService.HandleWorldBossReportKilledAsync(actor, reportAsk));
    }
}
