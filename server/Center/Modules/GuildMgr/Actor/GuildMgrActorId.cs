using Common.Actor;

namespace Center.Modules.GuildMgr.Actor;

/// <summary>按区服 SectorId 分片的公会管理中枢 ActorId（同区服创会与审批串行，不同区服 100% 并发隔离）</summary>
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
