using Common.Actor;

namespace Center.Modules.Friend.Actor;

/// <summary>单角色好友与黑名单领域 Actor（独占维护当前角色的 DbFriend，高并发处理列表查询、送礼加好感、解除拉黑与双边提交）</summary>
public sealed class FriendActor : Actor<FriendActorId, FriendActorState>
{
    public FriendActor(FriendActorId actorId, FriendActorState? actorState) : base(actorId, actorState)
    {
    }
}
