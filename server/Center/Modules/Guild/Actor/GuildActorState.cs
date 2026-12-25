using Common.Actor;
using Common.Db;

namespace Center.Modules.Guild.Actor;

/// <summary>单公会独占内存状态（由该公会的 GuildActor 唯一持有与落库）</summary>
public sealed class GuildActorState : IActorState
{
    public DbGuild? GuildDoc { get; set; }
}
