using Common.Actor;
using Common.Db;

namespace Center.Modules.Guild.Actor;

/// <summary>全服公会元数据内存缓存与成员映射状态（由 EnsureGuildStateAsync 首次加载初始化）</summary>
public sealed class GuildMgrActorState : IActorState
{
    public Dictionary<long, DbGuild> Guilds { get; } = new();
    public Dictionary<long, long> RoleGuildMap { get; } = new();
}
