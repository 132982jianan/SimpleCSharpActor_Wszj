using Common.Di;
using Game.ClientMessage;
using Game.Modules.Session.Actor;
using Proto;

namespace Game.Modules.Session.Handler;

/*
 功能：客户端账号登录校验与跨服原子占位请求处理器。
 */
public sealed class AccountLoginHandler : ISessionRequestHandler<AccountLoginReq>
{
    [Inject] private SessionService _sessionService = null!;

    public Task HandleAsync(SessionActor sessionActor, AccountLoginReq accountLoginReq)
    {
        return _sessionService.HandleAccountLoginAsync(sessionActor, accountLoginReq);
    }
}
