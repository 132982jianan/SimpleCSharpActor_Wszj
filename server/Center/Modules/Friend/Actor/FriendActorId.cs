using Common.Actor;

namespace Center.Modules.Friend.Actor;

/// <summary>按 RoleId 分片的好友领域 ActorId（单玩家独立邮箱，不同玩家 100% 并发无锁）</summary>
public readonly record struct FriendActorId(long RoleId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "FriendActor";
        }
    }

    public override string ToString()
    {
        return RoleId.ToString();
    }
}
