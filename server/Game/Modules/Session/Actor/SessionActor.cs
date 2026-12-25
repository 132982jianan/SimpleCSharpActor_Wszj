using Common.Actor;

namespace Game.Modules.Session.Actor;

/*
 功能：客户端加密 WebSocket 会话 Actor，明确绑定 SessionActorId 与 SessionActorState，串行处理连接收发、路由与踢出。
 */
public sealed class SessionActor : Actor<SessionActorId, SessionActorState>
{
    public SessionActor(SessionActorId sessionActorId, SessionActorState? initialState) : base(sessionActorId, initialState)
    {
    }
}
