using Common.Actor;

namespace Center.Modules.Match.Actor;

/// <summary>跨服副本与 1v1/3v3 竞技场匹配单例 ActorId</summary>
public readonly record struct MatchActorId(int Key) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "CrossMatchActor";
        }
    }

    public static MatchActorId Instance
    {
        get
        {
            return new MatchActorId(1);
        }
    }

    public override string ToString()
    {
        return Key.ToString();
    }
}
