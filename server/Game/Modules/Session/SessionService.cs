using Common.Actor;
using Common.Di;
using Common.Proto;
using Common.Service;
using Common.Time;
using Game.Modules.Session.Actor;
using Game.Modules.Session.Manager;
using Game.Net;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Game.Modules.Session;

/*
 功能：Session 领域对外唯一服务入口，负责封装对 Game.SessionActor 的所有投递/广播调用，并承接 SessionActorHandler 与 ClientHandler 的业务委托。
 */
public sealed class SessionService : IService, IGameTimeListener
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private SessionManager _sessionManager = null!;

    /*
     功能：（GameStart -> Game.SessionService）服务初始化完成后向全局逻辑时钟注册时间变更监听器。
     */
    public Task OnAfterInitAsync()
    {
        GameClock.Global.RegisterListener(this);
        return Task.CompletedTask;
    }

    /*
     功能：（GameWsServer -> Game.SessionActor）客户端完成 WS 握手建立连接后，以初始连接状态拉起对应的 SessionActor。
     */
    public void OnSessionConnected(GameClientConnection clientConnection)
    {
        // 1. 构造携带底层 WS 连接句柄的 SessionActor 初始状态
        var initialState = new SessionActorState(clientConnection.SessionId, clientConnection);

        // 2. 投递建连消息以创建并激活 SessionActor
        _actorManager.PostProtoWithInitialState<SessionActorId, SessionActorState, SessionConnectedAsk>(
            new SessionActorId(clientConnection.SessionId),
            new SessionConnectedAsk { SessionId = clientConnection.SessionId },
            initialState);
    }

    /*
     功能：（GameWsServer -> Game.SessionActor）将解密后的客户端上行 Protobuf 报文异步投递到对应 SessionActor 邮箱排队路由。
     */
    public void OnClientMessage(long sessionId, MsgId msgId, byte[] payloadBytes)
    {
        _actorManager.PostProto<SessionActorId, SessionActorState, SessionClientMsgAsk>(
            new SessionActorId(sessionId),
            new SessionClientMsgAsk { MsgId = (int)msgId, Body = ByteString.CopyFrom(payloadBytes) });
    }

    /*
     功能：（GameWsServer -> Game.SessionActor）底层 WS 连接断开或超时后，通知对应 SessionActor 执行断线收尾。
     */
    public void OnSessionDisconnected(long sessionId, string disconnectReason)
    {
        _actorManager.PostProto<SessionActorId, SessionActorState, SessionDisconnectedAsk>(
            new SessionActorId(sessionId),
            new SessionDisconnectedAsk { Reason = disconnectReason });
    }

    /*
     功能：（Game.AccountActor / Game.PlayerActor -> Game.SessionActor）序列化下行 Protobuf 消息并投递至指定 SessionActor 发送给客户端，可选同步回写 AccountId 与 RoleId。
     */
    public void PushMessage(long sessionId, IMessage protoMessage, string? accountId = null, long roleId = 0L)
    {
        // 1. 根据 Protobuf 类型自动解析下行协议号 MsgId
        var msgId = ClientMessageRegistry.ResolveMsgId(protoMessage);

        // 2. 序列化消息体并转调原始字节下行推送接口
        PushRaw(sessionId, (int)msgId, protoMessage.ToByteArray(), accountId, roleId);
    }

    /*
     功能：（Game.AccountActor / Game.PlayerActor -> Game.SessionActor）将已编码的下行协议号与原始字节投递至指定 SessionActor 写入发送队列。
     */
    public void PushRaw(long sessionId, int msgId, byte[] bodyBytes, string? accountId = null, long roleId = 0L)
    {
        _actorManager.PostProto<SessionActorId, SessionActorState, SessionPushAsk>(
            new SessionActorId(sessionId),
            new SessionPushAsk
            {
                SessionId = sessionId,
                MsgId = msgId,
                Body = ByteString.CopyFrom(bodyBytes),
                AccountId = accountId ?? string.Empty,
                RoleId = roleId
            });
    }

    /*
     功能：（Game.PlayerActor -> Game.SessionActor）标记目标会话进入跨服切出状态，防止后续 WS 断链误触发普通下线释放账号占位。
     */
    public void MarkTransferringOut(long sessionId)
    {
        _actorManager.PostProto<SessionActorId, SessionActorState, SessionMarkTransferringAsk>(
            new SessionActorId(sessionId),
            new SessionMarkTransferringAsk { Transferring = true });
    }

    /*
     功能：（Game.AccountActor -> Game.SessionActor）通知指定会话向客户端推送顶号或强制登出原因并主动断开连接。
     */
    public void KickSession(long sessionId, LogoutReason reason, string message)
    {
        _actorManager.PostProto<SessionActorId, SessionActorState, SessionKickAsk>(
            new SessionActorId(sessionId),
            new SessionKickAsk { Reason = (int)reason, Message = message });
    }

    /*
     功能：（GameStart -> Game.SessionActor）优雅停服时向所有存活 SessionActor 广播停服指令并等待全部下线落库完成。
     */
    public Task ShutdownAllSessionsAsync(string reason)
    {
        return _actorManager.FinalizeProtoAsync<SessionActorId, SessionActorState, SessionShutdownAsk>(
            new SessionShutdownAsk { Reason = reason });
    }

    /*
     功能：（GameClock -> Game.SessionActor）响应全局逻辑时间拨快或重置事件，向全部在线会话广播最新逻辑时间同步包。
     */
    public Task OnGameTimeChangedAsync(long newNowMillis, long newOffsetMillis, bool isReset)
    {
        _actorManager.BroadcastProto<SessionActorId, SessionActorState, SessionSyncGameTimeAsk>(
            new SessionSyncGameTimeAsk { ServerTime = newNowMillis, OffsetMillis = newOffsetMillis });
        return Task.CompletedTask;
    }

    /*
     功能：（GameWsServer -> Game.SessionActor）邮箱内处理客户端建连激活消息。
     */
    public Task<SessionConnectedAnswer> HandleConnectedAsync(SessionActor sessionActor, SessionConnectedAsk ask)
    {
        return _sessionManager.HandleConnectedAsync(sessionActor, ask);
    }

    /*
     功能：（GameWsServer -> Game.SessionActor）邮箱内处理客户端上行消息的三阶段直达分流。
     */
    public Task<SessionClientMsgAnswer> HandleClientMsgAsync(SessionActor sessionActor, SessionClientMsgAsk ask)
    {
        return _sessionManager.HandleClientMsgAsync(sessionActor, ask);
    }

    /*
     功能：（GameWsServer -> Game.SessionActor）邮箱内处理客户端心跳请求并向下游转发保活。
     */
    public Task HandleHeartBeatAsync(SessionActor sessionActor, HeartBeatReq req)
    {
        return _sessionManager.HandleHeartBeatAsync(sessionActor, req);
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）邮箱内处理客户端常规账号登录请求。
     */
    public Task HandleAccountLoginAsync(SessionActor sessionActor, AccountLoginReq req)
    {
        return _sessionManager.HandleAccountLoginAsync(sessionActor, req);
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）邮箱内处理客户端直连切服令牌登录请求。
     */
    public Task HandleTransferLoginReqAsync(SessionActor sessionActor, TransferLoginReq req)
    {
        return _sessionManager.HandleTransferLoginReqAsync(sessionActor, req);
    }

    /*
     功能：（Game.AccountActor / Game.PlayerActor -> Game.SessionActor）邮箱内处理业务层下行消息发送与会话身份同步。
     */
    public Task<SessionPushAnswer> HandlePushAsync(SessionActor sessionActor, SessionPushAsk ask)
    {
        return _sessionManager.HandlePushAsync(sessionActor, ask);
    }

    /*
     功能：（Game.PlayerActor -> Game.SessionActor）邮箱内处理跨服迁出标记设置请求。
     */
    public Task<SessionMarkTransferringAnswer> HandleMarkTransferringAsync(SessionActor sessionActor, SessionMarkTransferringAsk ask)
    {
        return _sessionManager.HandleMarkTransferringAsync(sessionActor, ask);
    }

    /*
     功能：（Game.SessionService -> Game.SessionActor）邮箱内处理逻辑时钟同步推送请求。
     */
    public Task<SessionSyncGameTimeAnswer> HandleSyncGameTimeAsync(SessionActor sessionActor, SessionSyncGameTimeAsk ask)
    {
        return _sessionManager.HandleSyncGameTimeAsync(sessionActor, ask);
    }

    /*
     功能：（Game.AccountActor -> Game.SessionActor）邮箱内处理踢下线与断开连接请求。
     */
    public Task<SessionKickAnswer> HandleKickAsync(SessionActor sessionActor, SessionKickAsk ask)
    {
        return _sessionManager.HandleKickAsync(sessionActor, ask);
    }

    /*
     功能：（GameWsServer -> Game.SessionActor）邮箱内处理底层连接断开后的账号登出通知与 Actor 销毁。
     */
    public Task<SessionDisconnectedAnswer> HandleDisconnectedAsync(SessionActor sessionActor, SessionDisconnectedAsk ask)
    {
        return _sessionManager.HandleDisconnectedAsync(sessionActor, ask);
    }

    /*
     功能：（GameStart -> Game.SessionActor）邮箱内处理停服广播通知、下线落库与会话清理。
     */
    public Task<SessionShutdownAnswer> HandleShutdownAsync(SessionActor sessionActor, SessionShutdownAsk ask)
    {
        return _sessionManager.HandleShutdownAsync(sessionActor, ask);
    }
}
