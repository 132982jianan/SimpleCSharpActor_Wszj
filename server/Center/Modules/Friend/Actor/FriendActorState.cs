using Common.Actor;
using Common.Db;
using Common.Db.Model;

namespace Center.Modules.Friend.Actor;

/// <summary>好友领域独占内存状态（按角色懒加载缓存、角色基础快照缓存与脏数据集合）</summary>
public sealed class FriendActorState : IActorState
{
    public Dictionary<long, DbFriend> FriendDocs { get; } = new();
    public Dictionary<long, FriendRelationDoc> RoleProfiles { get; } = new();
    public HashSet<long> DirtyRoleIds { get; } = new();
}
