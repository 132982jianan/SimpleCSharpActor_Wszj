using Common.Actor;

namespace Center.Modules.Friend.Actor;

/// <summary>好友与黑名单领域 Actor（独占内存关系缓存，异步批量刷盘）</summary>
public sealed class FriendActor : Actor<FriendActorId, FriendActorState>
{
    public FriendActor(FriendActorId actorId, FriendActorState? actorState) : base(actorId, actorState)
    {
    }
}
