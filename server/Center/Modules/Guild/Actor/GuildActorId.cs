using Common.Actor;

namespace Center.Modules.Guild.Actor;

/// <summary>按 GuildId 分片的单公会 ActorId（不同公会的捐献、科技升级与内部管理 100% 并发隔离）</summary>
public readonly record struct GuildActorId(long GuildId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "GuildActor";
        }
    }

    public override string ToString()
    {
        return GuildId.ToString();
    }
}
