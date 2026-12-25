using Common.Actor;
using Common.Db;

namespace Center.Modules.Mail.Actor;

/// <summary>单角色邮箱独占内存状态（首次懒加载进内存，后续查询全走内存，变更先改内存再落库）</summary>
public sealed class MailActorState : IActorState
{
    public bool LoadedFromDb { get; set; }
    public Dictionary<long, DbMail> Mails { get; } = new();
}
