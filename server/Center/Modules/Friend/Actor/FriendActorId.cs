using Common.Actor;

namespace Center.Modules.Friend.Actor;

/// <summary>好友领域单例 ActorId（保证双边加友/删友原子无死锁）</summary>
public readonly record struct FriendActorId(int Key) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "FriendActor";
        }
    }

    public static FriendActorId Instance
    {
        get
        {
            return new FriendActorId(1);
        }
    }

    public override string ToString()
    {
        return Key.ToString();
    }
}
