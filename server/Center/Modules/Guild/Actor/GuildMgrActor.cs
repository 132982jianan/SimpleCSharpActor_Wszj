using Common.Actor;

namespace Center.Modules.Guild.Actor;

/// <summary>公会管理与区服列表索引 Actor</summary>
public sealed class GuildMgrActor : Actor<GuildMgrActorId, GuildMgrActorState>
{
    public GuildMgrActor(GuildMgrActorId actorId, GuildMgrActorState? actorState) : base(actorId, actorState)
    {
    }
}
