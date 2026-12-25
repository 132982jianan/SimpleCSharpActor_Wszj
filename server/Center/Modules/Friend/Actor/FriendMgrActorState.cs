using Common.Actor;

namespace Center.Modules.Friend.Actor;

/// <summary>全服好友管理中枢单例状态（仅负责串行协调跨角色好友上限校验与双边提交，不重复缓存 DbFriend）</summary>
public sealed class FriendMgrActorState : IActorState
{
}
