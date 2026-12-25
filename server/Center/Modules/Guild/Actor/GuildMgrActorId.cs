using Common.Actor;

namespace Center.Modules.Guild.Actor;

/// <summary>公会管理与区服列表索引单例 ActorId</summary>
public readonly record struct GuildMgrActorId(int Key) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "GuildMgrActor";
        }
    }

    public static GuildMgrActorId Instance
    {
        get
        {
            return new GuildMgrActorId(1);
        }
    }

    public override string ToString()
    {
        return Key.ToString();
    }
}
