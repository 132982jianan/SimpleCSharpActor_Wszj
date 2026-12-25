using Common.Actor;

namespace Game.Modules.Player.Actor;

/// <summary>玩家角色主档逻辑 Actor 唯一标识</summary>
public readonly record struct PlayerActorId(long PlayerId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "PlayerActor";
        }
    }

    public override string ToString()
    {
        return PlayerId.ToString();
    }
}
