using Common.Actor;
using Common.Di;
using Common.Service;
using Game.Modules.Account;
using Game.Modules.Account.Actor;
using Rpc;

namespace Game.Modules.ActorHandler;

/// <summary>AccountActor 邮箱消息绑定器</summary>
public sealed class AccountActorHandler : IActorHandler
{
    [Inject] private AccountService _accountService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorHandlerBinder = actorManager.Serve<AccountActor, AccountActorId, AccountActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.SessionActor -> Game.AccountActor）账号原子占位登录、跨节点互踢并返回区服多角色列表。
        actorHandlerBinder.ProtoRequestSpawn<AccountLoginAsk, AccountLoginAnswer>(_accountService.HandleLoginAsync);

        //功能：（Game.SessionActor -> Game.AccountActor）直连切服核销令牌、原子交接占位并直接拉起目标服 PlayerActor。
        actorHandlerBinder.ProtoRequestSpawn<AccountTransferLoginAsk, AccountTransferLoginAnswer>(_accountService.HandleTransferLoginAsync);

        //功能：（Game.SessionActor -> Game.AccountActor）处理选角/创角/删角/随机名/进游戏及并发窗口保序消息。
        actorHandlerBinder.ProtoRequest<AccountClientMsgAsk, AccountClientMsgAnswer>(_accountService.HandleClientMsgAsync);

        /*******************非玩家请求*******************/

        //功能：（Game.SessionActor -> Game.AccountActor）转发选角阶段心跳保活。
        actorHandlerBinder.ProtoRequest<AccountHeartbeatAsk, AccountHeartbeatAnswer>(_accountService.HandleHeartbeatAsync);

        //功能：（Game.SessionActor -> Game.AccountActor）会话断开时保存角色并按切服标记决定是否释放 DbAccount 占位。
        actorHandlerBinder.ProtoRequest<AccountLogoutAsk, AccountLogoutAnswer>(_accountService.HandleLogoutAsync);

        //功能：（远端 GameRpc -> Game.AccountActor）跨服顶号互踢，踢下旧连接、落盘并释放占位。
        actorHandlerBinder.ProtoRequest<AccountKickAsk, AccountKickAnswer>(_accountService.HandleKickAsync);
    }
}
