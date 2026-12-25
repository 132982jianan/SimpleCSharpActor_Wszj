using Common.Actor;

namespace Center.Modules.FriendMgr.Actor;

/// <summary>按区服分片的好友管理中枢 Actor（串行协调同区服跨角色好友上限校验与双边提交，防止多人并发同意超上限）</summary>
public sealed class FriendMgrActor : Actor<FriendMgrActorId, FriendMgrActorState>
{
    public FriendMgrActor(FriendMgrActorId actorId, FriendMgrActorState? actorState) : base(actorId, actorState)
    {
    }
}
