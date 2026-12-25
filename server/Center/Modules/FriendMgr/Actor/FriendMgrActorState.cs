using Common.Actor;

namespace Center.Modules.FriendMgr.Actor;

/// <summary>按区服分片的好友管理中枢状态（仅负责串行协调同区服双边好友上限校验与提交，不重复缓存 DbFriend）</summary>
public sealed class FriendMgrActorState : IActorState
{
}
