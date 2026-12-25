using Common.Actor;
using Common.Db;

namespace Center.Modules.Friend.Actor;

/// <summary>单角色好友独占内存状态（由该角色的 FriendActor 唯一持有与落库）</summary>
public sealed class FriendActorState : IActorState
{
    public DbFriend FriendDoc { get; set; } = new();
}
