using Center.Modules.Match;
using Center.Modules.Match.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>MatchActor 邮箱消息绑定器（单一职责：入队与取消各自独立命令）</summary>
public sealed class MatchActorHandler : IActorHandler
{
    [Inject] private MatchService _matchService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<MatchActor, MatchActorId, MatchActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.MatchActor）加入跨服副本或 1v1/3v3 竞技场匹配队列并撮合开局。
        actorGroup.ProtoRequestSpawn<CenterMatchStartAsk, CenterMatchStartAnswer>((actor, startAsk, _) => _matchService.HandleMatchStartAsync(actor, startAsk));

        //功能：（Game.PlayerActor -> Center.MatchActor）取消当前跨服匹配排队。
        actorGroup.ProtoRequestSpawn<CenterMatchCancelAsk, CenterMatchCancelAnswer>((actor, cancelAsk, _) => _matchService.HandleMatchCancelAsync(actor, cancelAsk));
    }
}
