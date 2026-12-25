using Common.Di;
using Game.ClientMessage;
using Game.Modules.Account.Actor;
using Proto;

namespace Game.Modules.Account.Handler;

/// <summary>创建职业角色处理器</summary>
public sealed class RoleCreateHandler : IAccountRequestHandler<RoleCreateReq>
{
    [Inject] private AccountService _accountService = null!;

    public Task HandleAsync(AccountActor accountActor, RoleCreateReq roleCreateReq)
    {
        return _accountService.HandleRoleCreateReqAsync(accountActor, roleCreateReq);
    }
}
