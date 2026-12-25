using Common.Actor;
using Common.Db;

namespace Center.Modules.Friend.Actor;

/// <summary>好友领域独占内存状态（由 EnsureFriendStateAsync 首次从库全量加载初始化，后续查询全走内存）</summary>
public sealed class FriendActorState : IActorState
{
    public Dictionary<long, DbFriend> FriendDocs { get; } = new();
}
