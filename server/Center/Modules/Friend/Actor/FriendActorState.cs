using Common.Actor;
using Common.Db;

namespace Center.Modules.Friend.Actor;

/// <summary>单角色好友领域独占内存状态（仅持有当前角色自己的好友/申请/黑名单集合）</summary>
public sealed class FriendActorState : IActorState
{
    public DbFriend FriendDoc { get; set; } = new();
}
