using Common.Actor;
using Common.Di;
using Common.Service;
using Game.Modules.Session;
using Game.Modules.Session.Actor;
using Rpc;

namespace Game.Modules.ActorHandler;

/// <summary>SessionActor 邮箱消息绑定器（支持 SimpleKtActor 三阶段直达分流与切服标记）</summary>
public sealed class SessionActorHandler : IActorHandler
{
    [Inject] private SessionService _sessionService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorHandlerBinder = actorManager.Serve<SessionActor, SessionActorId, SessionActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.GameWsServer -> Game.SessionActor）按三阶段直达分流：Session 本地执行、Account 投递账号、Player 直投 PlayerActor。
        actorHandlerBinder.ProtoRequest<SessionClientMsgAsk, SessionClientMsgAnswer>(_sessionService.HandleClientMsgAsync);

        /*******************非玩家请求*******************/

        //功能：（Game.GameWsServer -> Game.SessionActor）WS RSA/AES 握手完成后创建本地会话 Actor 并持有发送句柄。
        actorHandlerBinder.ProtoSpawn<SessionConnectedAsk, SessionConnectedAnswer>(_sessionService.HandleConnectedAsync);

        //功能：（Game.AccountActor / Game.PlayerActor -> Game.SessionActor）向客户端加密连接写入下行消息并同步会话标识。
        actorHandlerBinder.ProtoRequest<SessionPushAsk, SessionPushAnswer>(_sessionService.HandlePushAsync);

        //功能：（Game.PlayerActor -> Game.SessionActor）标记当前会话为跨服切出断开，避免误触发普通下线清理。
        actorHandlerBinder.ProtoRequest<SessionMarkTransferringAsk, SessionMarkTransferringAnswer>(_sessionService.HandleMarkTransferringAsync);

        //功能：（Game.SessionService -> Game.SessionActor）逻辑时钟调整后向客户端推送最新逻辑时间。
        actorHandlerBinder.ProtoRequest<SessionSyncGameTimeAsk, SessionSyncGameTimeAnswer>(_sessionService.HandleSyncGameTimeAsync);

        //功能：（Game.AccountActor -> Game.SessionActor）向客户端推送顶号或登出原因并关闭旧连接。
        actorHandlerBinder.ProtoRequest<SessionKickAsk, SessionKickAnswer>(_sessionService.HandleKickAsync);

        //功能：（Game.GameWsServer -> Game.SessionActor）底层 WS 断开或超时后通知 AccountActor 按状态释放占位。
        actorHandlerBinder.ProtoRequest<SessionDisconnectedAsk, SessionDisconnectedAnswer>(_sessionService.HandleDisconnectedAsync);

        //功能：（Game.GameStart -> Game.SessionActor）优雅停服时向客户端推送停服通知并关闭会话。
        actorHandlerBinder.ProtoRequest<SessionShutdownAsk, SessionShutdownAnswer>(_sessionService.HandleShutdownAsync);
    }
}
