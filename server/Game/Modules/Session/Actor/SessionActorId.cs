using Common.Actor;

namespace Game.Modules.Session.Actor;

/// <summary>客户端 WebSocket 会话 Actor 唯一标识</summary>
public readonly record struct SessionActorId(long SessionId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "SessionActor";
        }
    }

    public override string ToString()
    {
        return SessionId.ToString();
    }
}
