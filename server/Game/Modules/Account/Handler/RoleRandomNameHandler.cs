using Common.Di;
using Game.ClientMessage;
using Game.Modules.Account.Actor;
using Proto;

namespace Game.Modules.Account.Handler;

/// <summary>随机角色昵称处理器</summary>
public sealed class RoleRandomNameHandler : IAccountRequestHandler<RoleRandomNameReq>
{
    [Inject] private AccountService _accountService = null!;

    public Task HandleAsync(AccountActor accountActor, RoleRandomNameReq roleRandomNameReq)
    {
        return _accountService.HandleRoleRandomNameReqAsync(accountActor, roleRandomNameReq);
    }
}
