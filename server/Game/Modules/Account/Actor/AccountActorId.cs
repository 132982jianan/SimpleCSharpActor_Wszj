using Common.Actor;

namespace Game.Modules.Account.Actor;

/// <summary>账号级独占 Actor 唯一标识（同账号在本节点严格单实例）</summary>
public readonly record struct AccountActorId(string AccountId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "AccountActor";
        }
    }

    public override string ToString()
    {
        return AccountId;
    }
}
