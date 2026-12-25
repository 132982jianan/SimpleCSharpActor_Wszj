using Common.Context;
using Common.Di;
using Common.Log;
using Common.Proto;
using Common.Time;
using Game.ClientMessage;
using Game.Modules.Account;
using Game.Modules.Player;
using Game.Modules.Session.Actor;
using Game.Modules.Transfer;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Game.Modules.Session.Manager;

/*
 功能：SessionActor 生命周期与三阶段直达路由管理器（1:1 对齐 SimpleKtActor SessionRouteManager）：
 1) Session 阶段（心跳/账号登录/切服登录）在 SessionActor 本地直接执行；
 2) Account 阶段（选角/创删）直接 PostProto 投递 Game.AccountActor；
 3) Player 阶段在 RoleId 已绑定后直接 PostProto 投递 Game.PlayerActor，不经 AccountActor 中转。
 */
public sealed class SessionManager
{
    [Inject] private PlayerRequestRegistry _requestRegistry = null!;
    [Inject] private AccountService _accountService = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private TransferService _transferService = null!;

    /*
     功能：（GameWsServer -> Game.SessionActor）处理新客户端连接激活，记录建连调试日志并返回就绪应答。
     */
    public Task<SessionConnectedAnswer> HandleConnectedAsync(SessionActor sessionActor, SessionConnectedAsk sessionConnectedAsk)
    {
        Serilog.Log.Debug("SessionActor 建立连接: sid={Sid}", sessionActor.Id.SessionId);
        return Task.FromResult(new SessionConnectedAnswer { Ok = true });
    }

    /*
     功能：（GameWsServer -> Game.SessionActor -> Game.AccountActor / Game.PlayerActor）按协议注册阶段执行三阶段直达分流与保序兜底转发。
     */
    public async Task<SessionClientMsgAnswer> HandleClientMsgAsync(SessionActor sessionActor, SessionClientMsgAsk sessionClientMsgAsk)
    {
        // 1. 校验会话状态及消息号对应的处理阶段
        var sessionActorState = sessionActor.State;
        if (sessionActorState is null)
        {
            return new SessionClientMsgAnswer { Ok = false };
        }

        var msgId = (MsgId)sessionClientMsgAsk.MsgId;
        var requestStage = _requestRegistry.GetStage(msgId);
        if (requestStage is null)
        {
            Serilog.Log.Warning("收到未注册客户端消息: sid={Sid}, msgId={MsgId}", sessionActorState.SessionId, msgId);
            return new SessionClientMsgAnswer { Ok = false };
        }

        var payloadBytes = sessionClientMsgAsk.Body.ToByteArray();

        // 2. Session 阶段直连处理器（心跳、账号登录、直连切服登录）直接本地执行
        if (requestStage == RequestStage.Session)
        {
            await _requestRegistry.DispatchAsync(RequestStage.Session, msgId, sessionActor, payloadBytes);
            return new SessionClientMsgAnswer { Ok = true };
        }

        // 3. 校验是否已完成账号登录，未登录则直接下发 AccountFailPush 拒绝
        if (string.IsNullOrEmpty(sessionActorState.AccountId))
        {
            SendToSessionState(sessionActorState, new AccountFailPush
            {
                Code = ErrorCode.ErrNotLoggedIn,
                Message = "请先完成账号登录"
            });
            return new SessionClientMsgAnswer { Ok = false };
        }

        // 4. Account 阶段（角色列表、创角、删角、选角进游戏）直接 PostProto 投递 AccountActor
        if (requestStage == RequestStage.Account)
        {
            if (msgId == MsgId.MsgPlayerLoginReq)
            {
                sessionActorState.RoleId = 0L;
            }
            _accountService.PostClientMsg(sessionActorState.AccountId, sessionActorState.SessionId, sessionClientMsgAsk.MsgId, payloadBytes);
            return new SessionClientMsgAnswer { Ok = true };
        }

        // 5. Player 阶段：已登录角色直接 PostProto 投递 PlayerActor（绝不绕道 AccountActor）
        if (sessionActorState.RoleId > 0L)
        {
            if (msgId == MsgId.MsgReturnToSelectRoleReq)
            {
                var currentRoleId = sessionActorState.RoleId;
                sessionActorState.RoleId = 0L;
                _playerService.PostClientMsg(currentRoleId, sessionActorState.SessionId, sessionClientMsgAsk.MsgId, payloadBytes);
                return new SessionClientMsgAnswer { Ok = true };
            }
            _playerService.PostClientMsg(sessionActorState.RoleId, sessionActorState.SessionId, sessionClientMsgAsk.MsgId, payloadBytes);
            return new SessionClientMsgAnswer { Ok = true };
        }

        // 6. 极短并发窗口保序兜底：首包 SessionPushAsk 尚未回写 RoleId 时经 AccountActor 排队保序
        _accountService.PostClientMsg(sessionActorState.AccountId, sessionActorState.SessionId, sessionClientMsgAsk.MsgId, payloadBytes);
        return new SessionClientMsgAnswer { Ok = true };
    }

    /*
     功能：（GameWsServer -> Game.SessionActor -> Game.PlayerActor / Game.AccountActor）回复客户端心跳校时，并按登录阶段向 PlayerActor 或 AccountActor 转发心跳驱动跨天检测。
     */
    public Task HandleHeartBeatAsync(SessionActor sessionActor, HeartBeatReq heartBeatReq)
    {
        // 1. 立即回传当前服务器逻辑时间戳给客户端
        var sessionActorState = sessionActor.MustState();
        SendToSessionState(sessionActorState, new HeartBeatResp { ServerTime = GameClock.Global.NowMillis });

        // 2. 按当前已绑定的角色或账号状态向下游转发心跳保活
        if (sessionActorState.RoleId > 0L)
        {
            _playerService.PostHeartbeat(sessionActorState.RoleId, sessionActorState.SessionId);
        }
        else if (!string.IsNullOrEmpty(sessionActorState.AccountId))
        {
            _accountService.PostHeartbeat(sessionActorState.AccountId, sessionActorState.SessionId);
        }
        return Task.CompletedTask;
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）校验节点类型与账号合法性，调用 AccountActor 执行跨服原子占位登录并绑定会话 AccountId。
     */
    public async Task HandleAccountLoginAsync(SessionActor sessionActor, AccountLoginReq accountLoginReq)
    {
        // 1. 校验节点类型：cross 跨服节点禁止常规账号登录，仅允许直连切服登录
        var sessionActorState = sessionActor.MustState();
        if (NodeContext.IsCrossGame)
        {
            SendToSessionState(sessionActorState, new AccountFailPush
            {
                Code = ErrorCode.ErrCrossNotSupported,
                Message = "跨服节点仅支持直连切服登录"
            });
            return;
        }

        // 2. 校验客户端提交的登录账号名格式与长度
        var loginName = (accountLoginReq.LoginName ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(loginName) || loginName.Length > 64)
        {
            SendToSessionState(sessionActorState, new AccountFailPush
            {
                Code = ErrorCode.LoginInvalidAccount,
                Message = "登录账号名不合法"
            });
            return;
        }

        // 3. 拼装全局唯一 AccountId 并请求 AccountActor 完成 MongoDB 原子占位登录
        var loginType = accountLoginReq.LoginType == LoginType.LoginUnknown ? LoginType.LoginDebug : accountLoginReq.LoginType;
        var accountId = $"{(int)loginType}_{loginName}";
        var accountLoginAnswer = await _accountService.LoginAsync(accountId, loginName, sessionActorState.SessionId);

        // 4. 登录成功则绑定会话 AccountId，失败则向客户端下发 AccountFailPush 错误码
        if (accountLoginAnswer is { Ok: true })
        {
            sessionActorState.AccountId = accountId;
        }
        else
        {
            var errorCode = accountLoginAnswer is not null ? (ErrorCode)accountLoginAnswer.ErrorCode : ErrorCode.ErrServerBusy;
            SendToSessionState(sessionActorState, new AccountFailPush
            {
                Code = errorCode,
                Message = accountLoginAnswer?.Message ?? "登录失败，请稍后重试"
            });
        }
    }

    /*
     功能：（Game.SessionActor -> Game.TransferService -> Game.AccountActor）核销一次性跨服切服令牌，驱动目标服 AccountActor 免选角直连加载角色并绑定会话身份。
     */
    public async Task HandleTransferLoginReqAsync(SessionActor sessionActor, TransferLoginReq transferLoginReq)
    {
        // 1. 向 TransferService 原子消费并校验一次性切服令牌
        var sessionActorState = sessionActor.MustState();
        var pendingRecord = _transferService.TryConsumeToken(transferLoginReq.TransferToken, transferLoginReq.RoleId);
        if (pendingRecord is null)
        {
            SendToSessionState(sessionActorState, new TransferLoginResp
            {
                Code = ErrorCode.ErrTransferInvalid,
                ServerTime = GameClock.Global.NowMillis,
                IsCrossServer = NodeContext.IsCrossGame
            });
            return;
        }

        // 2. 调用目标服 AccountActor 交接账号占位并拉起 PlayerActor 加载最新主档
        var transferAnswer = await _accountService.TransferLoginAsync(pendingRecord, sessionActorState.SessionId);

        // 3. 切服接管成功则直接绑定 AccountId 与 RoleId 开通 Player 直达路由，失败则返回错误码
        if (transferAnswer is { Ok: true })
        {
            sessionActorState.AccountId = pendingRecord.AccountId;
            sessionActorState.RoleId = pendingRecord.RoleId;
        }
        else
        {
            var errorCode = transferAnswer is not null ? (ErrorCode)transferAnswer.ErrorCode : ErrorCode.ErrTransferInvalid;
            SendToSessionState(sessionActorState, new TransferLoginResp
            {
                Code = errorCode,
                ServerTime = GameClock.Global.NowMillis,
                IsCrossServer = NodeContext.IsCrossGame
            });
        }
    }

    /*
     功能：（Game.AccountActor / Game.PlayerActor -> Game.SessionActor）同步会话绑定的 AccountId/RoleId，并将下行消息写入底层 WS 发送队列。
     */
    public Task<SessionPushAnswer> HandlePushAsync(SessionActor sessionActor, SessionPushAsk sessionPushAsk)
    {
        // 1. 检查会话状态是否仍有效
        var sessionActorState = sessionActor.State;
        if (sessionActorState is null)
        {
            return Task.FromResult(new SessionPushAnswer { Ok = false });
        }

        // 2. 如有携带最新账号或角色标识，同步回写以支撑后续 Player 阶段直达分流
        if (!string.IsNullOrEmpty(sessionPushAsk.AccountId))
        {
            sessionActorState.AccountId = sessionPushAsk.AccountId;
        }
        if (sessionPushAsk.RoleId > 0L)
        {
            sessionActorState.RoleId = sessionPushAsk.RoleId;
        }

        // 3. 记录下行协议日志并投递至 WS 连接异步发送队列
        var msgId = (MsgId)sessionPushAsk.MsgId;
        MsgLog.LogClientSendBytes(sessionActorState.AccountId, sessionActorState.RoleId, msgId, sessionPushAsk.Body);
        var enqueued = sessionActorState.Connection.EnqueueSend(msgId, sessionPushAsk.Body.ToByteArray());
        return Task.FromResult(new SessionPushAnswer { Ok = enqueued });
    }

    /*
     功能：（Game.PlayerActor -> Game.SessionActor）设置当前会话的跨服切出标志，防止后续断链误清跨服交接占位。
     */
    public Task<SessionMarkTransferringAnswer> HandleMarkTransferringAsync(SessionActor sessionActor, SessionMarkTransferringAsk markAsk)
    {
        var sessionActorState = sessionActor.State;
        if (sessionActorState is not null)
        {
            sessionActorState.IsTransferringOut = markAsk.Transferring;
        }
        return Task.FromResult(new SessionMarkTransferringAnswer { Ok = true });
    }

    /*
     功能：（Game.SessionService -> Game.SessionActor）向当前在线客户端推送全局逻辑时钟同步包 GameTimeSyncPush。
     */
    public Task<SessionSyncGameTimeAnswer> HandleSyncGameTimeAsync(SessionActor sessionActor, SessionSyncGameTimeAsk syncAsk)
    {
        var sessionActorState = sessionActor.State;
        if (sessionActorState is not null)
        {
            SendToSessionState(sessionActorState, new GameTimeSyncPush
            {
                ServerTime = syncAsk.ServerTime,
                OffsetMillis = syncAsk.OffsetMillis
            });
        }
        return Task.FromResult(new SessionSyncGameTimeAnswer { Ok = true });
    }

    /*
     功能：（Game.AccountActor -> Game.SessionActor）向被顶号或强踢客户端推送登出原因、关闭底层连接并销毁 SessionActor。
     */
    public Task<SessionKickAnswer> HandleKickAsync(SessionActor sessionActor, SessionKickAsk kickAsk)
    {
        // 1. 下发 AccountLogoutPush 通知客户端并请求关闭底层 WS 连接
        var sessionActorState = sessionActor.State;
        if (sessionActorState is not null)
        {
            SendToSessionState(sessionActorState, new AccountLogoutPush
            {
                Reason = (LogoutReason)kickAsk.Reason,
                Message = kickAsk.Message
            });
            sessionActorState.Connection.RequestClose();
            sessionActorState.AccountId = null;
            sessionActorState.RoleId = 0L;
        }

        // 2. 销毁当前 SessionActor 释放邮箱资源
        sessionActor.Close();
        return Task.FromResult(new SessionKickAnswer { Ok = true });
    }

    /*
     功能：（GameWsServer -> Game.SessionActor -> Game.AccountActor）底层连接断开后，若已登录账号则通知 AccountActor 按是否切出执行登出清理，最后销毁 SessionActor。
     */
    public async Task<SessionDisconnectedAnswer> HandleDisconnectedAsync(SessionActor sessionActor, SessionDisconnectedAsk disconnectedAsk)
    {
        // 1. 已绑定账号时调用 AccountActor 执行角色下线与占位释放（跨服切出时保留交接占位）
        var sessionActorState = sessionActor.State;
        if (sessionActorState is not null && !string.IsNullOrEmpty(sessionActorState.AccountId))
        {
            await _accountService.LogoutAsync(
                sessionActorState.AccountId,
                sessionActorState.SessionId,
                sessionActorState.IsTransferringOut,
                disconnectedAsk.Reason);
        }

        // 2. 销毁当前 SessionActor
        sessionActor.Close();
        return new SessionDisconnectedAnswer { Ok = true };
    }

    /*
     功能：（GameStart -> Game.SessionActor -> Game.AccountActor）停服时推送停服登出通知、断开连接、等待账号与角色安全落库后销毁 SessionActor。
     */
    public async Task<SessionShutdownAnswer> HandleShutdownAsync(SessionActor sessionActor, SessionShutdownAsk shutdownAsk)
    {
        // 1. 向客户端下发停服通知并主动关闭底层连接
        var sessionActorState = sessionActor.State;
        if (sessionActorState is not null)
        {
            SendToSessionState(sessionActorState, new AccountLogoutPush
            {
                Reason = LogoutReason.LogoutServerShutdown,
                Message = shutdownAsk.Reason
            });
            sessionActorState.Connection.RequestClose();

            // 2. 若已登录账号，同步等待 AccountActor 与 PlayerActor 完成下线存盘与锁释放
            if (!string.IsNullOrEmpty(sessionActorState.AccountId))
            {
                await _accountService.LogoutAsync(
                    sessionActorState.AccountId,
                    sessionActorState.SessionId,
                    isTransferOut: false,
                    shutdownAsk.Reason);
            }
        }

        // 3. 销毁当前 SessionActor
        sessionActor.Close();
        return new SessionShutdownAnswer { Ok = true };
    }

    /*
     功能：（Game.SessionActor 邮箱内）在会话邮箱内部直接编码下行 Protobuf 协议、输出发送日志并写入底层 WS 发送队列。
     */
    public static void SendToSessionState(SessionActorState sessionActorState, IMessage protoMessage)
    {
        // 1. 解析下行协议号并序列化 Protobuf 字节数组
        var msgId = ClientMessageRegistry.ResolveMsgId(protoMessage);
        var bodyBytes = protoMessage.ToByteArray();

        // 2. 记录下行协议日志并入队至底层连接异步发送
        MsgLog.LogClientSend(sessionActorState.AccountId, sessionActorState.RoleId, msgId, protoMessage, bodyBytes.Length);
        sessionActorState.Connection.EnqueueSend(msgId, bodyBytes);
    }
}
