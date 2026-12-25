using Common.Actor;

namespace Center.Modules.Chat.Actor;

/// <summary>按频道键（世界/区服/公会/队伍/私聊对）分片的聊天 ActorId（不同频道 100% 并发隔离）</summary>
public readonly record struct ChatActorId(string ChannelKey) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "ChatActor";
        }
    }

    public override string ToString()
    {
        return ChannelKey;
    }
}
