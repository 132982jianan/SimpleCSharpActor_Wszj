using Common.Actor;

namespace Center.Modules.FriendMgr.Actor;

/// <summary>按区服 SectorId 分片的好友管理中枢 ActorId（同区服双边好友操作串行，不同区服 100% 并发隔离）</summary>
public readonly record struct FriendMgrActorId(int SectorId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "FriendMgrActor";
        }
    }

    public override string ToString()
    {
        return SectorId.ToString();
    }
}
