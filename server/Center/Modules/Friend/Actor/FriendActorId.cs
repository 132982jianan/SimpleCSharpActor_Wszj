using Common.Actor;

namespace Center.Modules.Friend.Actor;

/// <summary>按 RoleId 分片的单角色好友 ActorId（不同玩家的列表查询与送礼 100% 并发无锁）</summary>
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
