using Common.Di;
using Game.ClientMessage;
using Game.Modules.Account.Actor;
using Proto;

namespace Game.Modules.Account.Handler;

/// <summary>删除角色处理器</summary>
public sealed class RoleDeleteHandler : IAccountRequestHandler<RoleDeleteReq>
{
    [Inject] private AccountService _accountService = null!;

    public Task HandleAsync(AccountActor accountActor, RoleDeleteReq roleDeleteReq)
    {
        return _accountService.HandleRoleDeleteReqAsync(accountActor, roleDeleteReq);
    }
}
