using Common.Actor;

namespace Game.Modules.Account.Actor;

/*
 功能：账号会话占位 Actor，明确绑定 AccountActorId 与 AccountActorState，串行处理跨服原子占位、顶号互踢与选服登录。
 */
public sealed class AccountActor : Actor<AccountActorId, AccountActorState>
{
    public AccountActor(AccountActorId accountActorId, AccountActorState? initialState) : base(accountActorId, initialState)
    {
    }
}
