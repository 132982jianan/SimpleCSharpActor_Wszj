using Common.Actor;

namespace Center.Modules.Player.Actor;

/// <summary>全服在线玩家路由索引单例 ActorId</summary>
public readonly record struct CenterPlayerMgrActorId(int Key) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "CenterPlayerMgrActor";
        }
    }

    public static CenterPlayerMgrActorId Instance
    {
        get
        {
            return new CenterPlayerMgrActorId(1);
        }
    }

    public override string ToString()
    {
        return Key.ToString();
    }
}
