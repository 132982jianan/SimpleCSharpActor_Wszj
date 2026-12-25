using Common.Actor;

namespace Center.Modules.Guild.Actor;

/// <summary>按 SectorId 分片的公会管理 ActorId（各区服公会 100% 并发隔离，仅加载本区服公会）</summary>
public readonly record struct GuildMgrActorId(int SectorId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "GuildMgrActor";
        }
    }

    public override string ToString()
    {
        return SectorId.ToString();
    }
}
