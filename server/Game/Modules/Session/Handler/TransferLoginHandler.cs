using Common.Di;
using Game.ClientMessage;
using Game.Modules.Session.Actor;
using Proto;

namespace Game.Modules.Session.Handler;

/// <summary>跨服直连免选角令牌登录请求处理器</summary>
public sealed class TransferLoginHandler : ISessionRequestHandler<TransferLoginReq>
{
    [Inject] private SessionService _sessionService = null!;

    public Task HandleAsync(SessionActor sessionActor, TransferLoginReq transferLoginReq)
    {
        return _sessionService.HandleTransferLoginReqAsync(sessionActor, transferLoginReq);
    }
}
