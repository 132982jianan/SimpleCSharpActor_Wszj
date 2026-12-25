using Common.Di;
using Game.ClientMessage;
using Game.Modules.Account.Actor;
using Proto;

namespace Game.Modules.Account.Handler;

/// <summary>选定角色进入游戏处理器</summary>
public sealed class PlayerLoginHandler : IAccountRequestHandler<PlayerLoginReq>
{
    [Inject] private AccountService _accountService = null!;

    public Task HandleAsync(AccountActor accountActor, PlayerLoginReq playerLoginReq)
    {
        return _accountService.HandlePlayerLoginReqAsync(accountActor, playerLoginReq);
    }
}
