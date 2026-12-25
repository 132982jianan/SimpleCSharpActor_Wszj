using Common.Actor;

namespace Center.Modules.Player.Actor;

/// <summary>全服在线玩家路由索引 Actor</summary>
public sealed class CenterPlayerMgrActor : Actor<CenterPlayerMgrActorId, CenterPlayerMgrActorState>
{
    public CenterPlayerMgrActor(CenterPlayerMgrActorId actorId, CenterPlayerMgrActorState? actorState) : base(actorId, actorState)
    {
    }
}
