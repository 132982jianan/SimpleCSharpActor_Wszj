using Common.Actor;

namespace Center.Modules.Mail.Actor;

/// <summary>单角色邮箱 Actor（运行于 Center，独占内存邮件缓存并异步批量落库）</summary>
public sealed class MailActor : Actor<MailActorId, MailActorState>
{
    public MailActor(MailActorId actorId, MailActorState? actorState) : base(actorId, actorState)
    {
    }
}
