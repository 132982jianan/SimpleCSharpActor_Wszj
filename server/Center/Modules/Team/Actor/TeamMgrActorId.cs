using Common.Actor;

namespace Center.Modules.Team.Actor;

/// <summary>跨服组队中枢单例 ActorId</summary>
public readonly record struct TeamMgrActorId(int Key) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "TeamMgrActor";
        }
    }

    public static TeamMgrActorId Instance
    {
        get
        {
            return new TeamMgrActorId(1);
        }
    }

    public override string ToString()
    {
        return Key.ToString();
    }
}
