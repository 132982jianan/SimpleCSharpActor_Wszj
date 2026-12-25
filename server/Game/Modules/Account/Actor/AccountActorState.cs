using Common.Actor;

namespace Game.Modules.Account.Actor;

/// <summary>AccountActor 独占状态（绑定账号、当前区服、活跃会话与已登录角色 ID）</summary>
public sealed class AccountActorState : IActorState
{
    public string AccountId { get; set; } = string.Empty;
    public string LoginName { get; set; } = string.Empty;
    public int SectorId { get; set; } = 1;
    public long SessionId { get; set; }
    public long ActiveRoleId { get; set; }
    public long TransferEpoch { get; set; }
}
