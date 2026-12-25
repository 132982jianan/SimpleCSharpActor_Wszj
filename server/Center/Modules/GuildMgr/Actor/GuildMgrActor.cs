using Common.Actor;

namespace Center.Modules.GuildMgr.Actor;

/// <summary>按区服分片的公会管理中枢 Actor（仅维护本区路由索引，串行协调创会、入会、退会解散、审批与踢人）</summary>
public sealed class GuildMgrActor : Actor<GuildMgrActorId, GuildMgrActorState>
{
    public GuildMgrActor(GuildMgrActorId actorId, GuildMgrActorState? actorState) : base(actorId, actorState)
    {
    }
}
