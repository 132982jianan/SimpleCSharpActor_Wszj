using Common.Actor;
using Common.Db;

namespace Center.Modules.Mail.Actor;

/// <summary>单角色邮箱独占内存状态（支持首次懒加载、脏数据异步批量刷盘与空闲回收）</summary>
public sealed class MailActorState : IActorState
{
    public bool LoadedFromDb { get; set; }
    public long LastActiveMillis { get; set; }
    public Dictionary<long, DbMail> Mails { get; } = new();
    public HashSet<long> DirtyUpsertIds { get; } = new();
    public HashSet<long> DirtyDeleteIds { get; } = new();

    public bool HasPendingChanges
    {
        get
        {
            return DirtyUpsertIds.Count > 0 || DirtyDeleteIds.Count > 0;
        }
    }
}
