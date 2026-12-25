using Common.Actor;

namespace Center.Modules.Friend.Actor;

/// <summary>全服好友管理中枢单例 ActorId</summary>
public readonly record struct FriendMgrActorId(int Key) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "FriendMgrActor";
        }
    }

    public static FriendMgrActorId Instance
    {
        get
        {
            return new FriendMgrActorId(1);
        }
    }

    public override string ToString()
    {
        return Key.ToString();
    }
}
