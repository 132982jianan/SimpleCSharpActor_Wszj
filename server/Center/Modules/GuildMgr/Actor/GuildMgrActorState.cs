using Common.Actor;

namespace Center.Modules.GuildMgr.Actor;

/// <summary>按区服分片的公会管理中枢轻量路由索引状态（仅维护本区 GuildIds、公会名唯一性映射与 RoleGuildMap，串行防止多人/多公会并发同意）</summary>
public sealed class GuildMgrActorState : IActorState
{
    public HashSet<long> GuildIds { get; } = new();
    public Dictionary<string, long> GuildNameToId { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<long, long> RoleGuildMap { get; } = new();
}
