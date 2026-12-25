using Common.Actor;

namespace Center.Modules.Guild.Actor;

/// <summary>单公会独占领域 Actor（按 GuildId 分片，独占维护单个 DbGuild，高并发处理捐献、科技升级、改公告、任免与转让会长）</summary>
public sealed class GuildActor : Actor<GuildActorId, GuildActorState>
{
    public GuildActor(GuildActorId actorId, GuildActorState? actorState) : base(actorId, actorState)
    {
    }
}
