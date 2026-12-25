using Common.Actor;
using Common.Db;
using Common.Db.Model;

namespace Center.Modules.Friend.Actor;

/// <summary>好友领域独占内存状态（按角色懒加载缓存与角色基础快照缓存，查询全走内存，变更先改内存再落库）</summary>
public sealed class FriendActorState : IActorState
{
    public Dictionary<long, DbFriend> FriendDocs { get; } = new();
    public Dictionary<long, FriendRelationDoc> RoleProfiles { get; } = new();
}
