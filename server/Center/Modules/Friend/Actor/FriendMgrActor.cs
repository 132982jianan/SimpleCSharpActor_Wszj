using Common.Actor;

namespace Center.Modules.Friend.Actor;

/// <summary>全服好友管理中枢单例 Actor（单邮箱串行校验双方好友上限与双边关系原子变更，防止多人并发同意突破上限）</summary>
public sealed class FriendMgrActor : Actor<FriendMgrActorId, FriendMgrActorState>
{
    public FriendMgrActor(FriendMgrActorId actorId, FriendMgrActorState? actorState) : base(actorId, actorState)
    {
    }
}
