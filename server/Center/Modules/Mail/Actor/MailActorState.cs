using Common.Actor;
using Common.Db;

namespace Center.Modules.Mail.Actor;

/// <summary>单角色邮箱独占内存状态（由 EnsureMailStateAsync 首次加载初始化，后续查询全走内存）</summary>
public sealed class MailActorState : IActorState
{
    public Dictionary<long, DbMail> Mails { get; } = new();
}
