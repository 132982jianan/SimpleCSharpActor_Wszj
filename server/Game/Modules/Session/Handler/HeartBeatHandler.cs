using Common.Di;
using Game.ClientMessage;
using Game.Modules.Session.Actor;
using Proto;

namespace Game.Modules.Session.Handler;

/*
 功能：客户端心跳保活与服务器逻辑时钟校时请求处理器。
 */
public sealed class HeartBeatHandler : ISessionRequestHandler<HeartBeatReq>
{
    [Inject] private SessionService _sessionService = null!;

    public Task HandleAsync(SessionActor sessionActor, HeartBeatReq heartBeatReq)
    {
        return _sessionService.HandleHeartBeatAsync(sessionActor, heartBeatReq);
    }
}
