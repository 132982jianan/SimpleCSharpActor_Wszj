using System.Collections.Concurrent;
using Common.Actor;
using Common.Di;
using Common.Service;
using Game.Modules.Account.Actor;
using Game.Modules.Account.Manager;
using Game.Modules.Transfer.Model;
using Google.Protobuf;
using Proto;
using Rpc;

namespace Game.Modules.Account;

/*
 功能：Account 领域对外唯一服务入口，负责封装对 Game.AccountActor 的全部消息调用，并承接 AccountActorHandler 与账号阶段 ClientHandler 的业务委托。
 */
public sealed class AccountService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private AccountManager _accountManager = null!;

    private readonly ConcurrentDictionary<string, PendingTransferRecord> _activeTransferContext = new(StringComparer.Ordinal);

    /*
     功能：（Game.SessionActor -> Game.AccountActor）发起常规账号登录调用，在 AccountActor 内执行跨服原子占位与顶号裁决。
     */
    public Task<AccountLoginAnswer?> LoginAsync(string accountId, string loginName, long sessionId)
    {
        return _actorManager.CallProtoAsync<AccountActorId, AccountActorState, AccountLoginAsk, AccountLoginAnswer>(
            new AccountActorId(accountId),
            new AccountLoginAsk { AccountId = accountId, LoginName = loginName, SessionId = sessionId });
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）暂存待切入上下文并同步调用目标服 AccountActor 执行切服账号接管与角色加载。
     */
    public async Task<AccountTransferLoginAnswer?> TransferLoginAsync(PendingTransferRecord pendingRecord, long sessionId)
    {
        // 1. 按账号标识暂存切服目标场景上下文供 AccountActor 邮箱内读取
        _activeTransferContext[pendingRecord.AccountId] = pendingRecord;
        try
        {
            // 2. 发起切服登录 RPC 调用拉起目标服 AccountActor 并交接占位
            return await _actorManager.CallProtoAsync<AccountActorId, AccountActorState, AccountTransferLoginAsk, AccountTransferLoginAnswer>(
                new AccountActorId(pendingRecord.AccountId),
                new AccountTransferLoginAsk
                {
                    AccountId = pendingRecord.AccountId,
                    LoginName = pendingRecord.LoginName,
                    RoleId = pendingRecord.RoleId,
                    SectorId = pendingRecord.SectorId,
                    SessionId = sessionId,
                    TransferEpoch = pendingRecord.TransferEpoch
                });
        }
        finally
        {
            // 3. 无论接管成功或失败均及时移除临时切服上下文
            _activeTransferContext.TryRemove(pendingRecord.AccountId, out _);
        }
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）投递 Account 阶段客户端上行消息（或角色刚登录瞬间的保序兜底包）。
     */
    public void PostClientMsg(string accountId, long sessionId, int msgId, byte[] bodyBytes)
    {
        _actorManager.PostProto<AccountActorId, AccountActorState, AccountClientMsgAsk>(
            new AccountActorId(accountId),
            new AccountClientMsgAsk
            {
                SessionId = sessionId,
                MsgId = msgId,
                Body = ByteString.CopyFrom(bodyBytes)
            });
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）投递选角阶段会话心跳，若已拉起角色则由 AccountActor 继续转发给 PlayerActor。
     */
    public void PostHeartbeat(string accountId, long sessionId)
    {
        _actorManager.PostProto<AccountActorId, AccountActorState, AccountHeartbeatAsk>(
            new AccountActorId(accountId),
            new AccountHeartbeatAsk { SessionId = sessionId });
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）通知 AccountActor 执行断线或停服登出清理与账号锁释放。
     */
    public Task<AccountLogoutAnswer?> LogoutAsync(string accountId, long sessionId, bool isTransferOut, string reason)
    {
        return _actorManager.CallProtoAsync<AccountActorId, AccountActorState, AccountLogoutAsk, AccountLogoutAnswer>(
            new AccountActorId(accountId),
            new AccountLogoutAsk
            {
                SessionId = sessionId,
                IsTransferOut = isTransferOut,
                Reason = reason
            });
    }

    /*
     功能：（远端 Game -> GameRpcImpl -> Game.AccountActor）跨节点顶号时同步调用本服 AccountActor 踢出旧会话并释放账号占位。
     */
    public Task<AccountKickAnswer?> KickAccountAsync(string accountId, int reason, string message)
    {
        return _actorManager.CallProtoAsync<AccountActorId, AccountActorState, AccountKickAsk, AccountKickAnswer>(
            new AccountActorId(accountId),
            new AccountKickAsk { Reason = reason, Message = message });
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）邮箱内处理常规账号登录占位与角色列表下发。
     */
    public Task<AccountLoginAnswer> HandleLoginAsync(AccountActor accountActor, AccountLoginAsk loginAsk, bool spawning)
    {
        return _accountManager.HandleLoginAsync(accountActor, loginAsk, spawning);
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）邮箱内提取暂存切服记录并委托 AccountManager 执行直连切服接管。
     */
    public Task<AccountTransferLoginAnswer> HandleTransferLoginAsync(AccountActor accountActor, AccountTransferLoginAsk transferAsk, bool spawning)
    {
        // 1. 校验本地暂存的切服上下文是否仍有效
        if (!_activeTransferContext.TryGetValue(transferAsk.AccountId, out var pendingRecord))
        {
            return Task.FromResult(new AccountTransferLoginAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrTransferInvalid });
        }

        // 2. 委托 AccountManager 完成账号占位交接与 PlayerActor 拉起
        return _accountManager.HandleTransferLoginAsync(accountActor, transferAsk, pendingRecord);
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）邮箱内处理账号阶段客户端消息路由与并发窗口兜底转发。
     */
    public Task<AccountClientMsgAnswer> HandleClientMsgAsync(AccountActor accountActor, AccountClientMsgAsk clientMsgAsk)
    {
        return _accountManager.HandleClientMsgAsync(accountActor, clientMsgAsk);
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）邮箱内处理账号心跳并在存在活跃角色时转发至 PlayerActor。
     */
    public Task<AccountHeartbeatAnswer> HandleHeartbeatAsync(AccountActor accountActor, AccountHeartbeatAsk heartbeatAsk)
    {
        return _accountManager.HandleHeartbeatAsync(accountActor, heartbeatAsk);
    }

    /*
     功能：（Game.SessionActor -> Game.AccountActor）邮箱内处理账号登出、角色下线存盘与数据库锁释放。
     */
    public Task<AccountLogoutAnswer> HandleLogoutAsync(AccountActor accountActor, AccountLogoutAsk logoutAsk)
    {
        return _accountManager.HandleLogoutAsync(accountActor, logoutAsk);
    }

    /*
     功能：（远端 Game -> GameRpcImpl -> Game.AccountActor）邮箱内处理跨节点顶号强踢与资源清理。
     */
    public Task<AccountKickAnswer> HandleKickAsync(AccountActor accountActor, AccountKickAsk kickAsk)
    {
        return _accountManager.HandleKickAsync(accountActor, kickAsk);
    }

    /*
     功能：（Game.AccountActor 邮箱内）处理客户端查询当前区服角色列表请求。
     */
    public Task HandleRoleListReqAsync(AccountActor accountActor, RoleListReq req)
    {
        return _accountManager.HandleRoleListReqAsync(accountActor, req);
    }

    /*
     功能：（Game.AccountActor 邮箱内）处理客户端创建新角色请求。
     */
    public Task HandleRoleCreateReqAsync(AccountActor accountActor, RoleCreateReq req)
    {
        return _accountManager.HandleRoleCreateReqAsync(accountActor, req);
    }

    /*
     功能：（Game.AccountActor 邮箱内）处理客户端逻辑删除角色请求。
     */
    public Task HandleRoleDeleteReqAsync(AccountActor accountActor, RoleDeleteReq req)
    {
        return _accountManager.HandleRoleDeleteReqAsync(accountActor, req);
    }

    /*
     功能：（Game.AccountActor 邮箱内）处理客户端生成随机角色昵称请求。
     */
    public Task HandleRoleRandomNameReqAsync(AccountActor accountActor, RoleRandomNameReq req)
    {
        return _accountManager.HandleRoleRandomNameReqAsync(accountActor, req);
    }

    /*
     功能：（Game.AccountActor -> Game.PlayerActor）处理客户端选角进入游戏请求并拉起对应 PlayerActor。
     */
    public Task HandlePlayerLoginReqAsync(AccountActor accountActor, PlayerLoginReq req)
    {
        return _accountManager.HandlePlayerLoginReqAsync(accountActor, req);
    }
}
