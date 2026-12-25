using Common.Actor;

namespace Center.Modules.Match.Actor;

/// <summary>跨服副本与竞技场匹配 Actor</summary>
public sealed class MatchActor : Actor<MatchActorId, MatchActorState>
{
    public MatchActor(MatchActorId actorId, MatchActorState? actorState) : base(actorId, actorState)
    {
    }
}
