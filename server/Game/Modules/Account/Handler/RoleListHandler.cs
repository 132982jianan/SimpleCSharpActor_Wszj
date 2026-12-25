using Common.Di;
using Game.ClientMessage;
using Game.Modules.Account.Actor;
using Proto;

namespace Game.Modules.Account.Handler;

/// <summary>查询当前区服角色列表处理器</summary>
public sealed class RoleListHandler : IAccountRequestHandler<RoleListReq>
{
    [Inject] private AccountService _accountService = null!;

    public Task HandleAsync(AccountActor accountActor, RoleListReq roleListReq)
    {
        return _accountService.HandleRoleListReqAsync(accountActor, roleListReq);
    }
}
