using Common.Actor;

namespace Center.Modules.Match.Actor;

/// <summary>按匹配队列键（MatchMode:DungeonId）分片的跨服匹配 ActorId（不同玩法与副本队列 100% 并发撮合）</summary>
public readonly record struct MatchActorId(string QueueKey) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "CrossMatchActor";
        }
    }

    public override string ToString()
    {
        return QueueKey;
    }
}
