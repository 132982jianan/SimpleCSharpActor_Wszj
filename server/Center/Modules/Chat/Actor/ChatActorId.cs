using Common.Actor;

namespace Center.Modules.Chat.Actor;

/// <summary>多频道聊天单例 ActorId</summary>
public readonly record struct ChatActorId(int Key) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "ChatActor";
        }
    }

    public static ChatActorId Instance
    {
        get
        {
            return new ChatActorId(1);
        }
    }

    public override string ToString()
    {
        return Key.ToString();
    }
}
