using Common.Actor;

namespace Center.Modules.Mail.Actor;

/// <summary>按 RoleId 分片的邮箱 ActorId（单角色邮箱严格串行无锁，防并发重领且互不阻塞）</summary>
public readonly record struct MailActorId(long RoleId) : IActorId
{
    public static string ActorTypeName
    {
        get
        {
            return "MailActor";
        }
    }

    public override string ToString()
    {
        return RoleId.ToString();
    }
}
