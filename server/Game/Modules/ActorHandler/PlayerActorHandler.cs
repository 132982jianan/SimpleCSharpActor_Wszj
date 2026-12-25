using Common.Actor;
using Common.Di;
using Common.Service;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Rpc;

namespace Game.Modules.ActorHandler;

/// <summary>PlayerActor 邮箱消息绑定器（单一职责：一个业务回调对应一对独立命令）</summary>
public sealed class PlayerActorHandler : IActorHandler
{
    [Inject] private PlayerService _playerService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorHandlerBinder = actorManager.Serve<PlayerActor, PlayerActorId, PlayerActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.SessionActor -> Game.PlayerActor）已登录角色直接接收全部游戏内高频业务消息（零中转）。
        actorHandlerBinder.ProtoRequest<PlayerClientMsgAsk, PlayerClientMsgAnswer>(_playerService.HandleClientMsgAsync);

        /*******************非玩家请求*******************/

        //功能：（Game.AccountActor -> Game.PlayerActor）从共享单 MongoDB 加载角色主档并初始化登录事件流水线。
        actorHandlerBinder.ProtoRequestSpawn<PlayerEnterGameAsk, PlayerEnterGameAnswer>(_playerService.HandleEnterGameAsync);

        //功能：（Game.SessionActor -> Game.PlayerActor）心跳触发跨日检查。
        actorHandlerBinder.ProtoRequest<PlayerHeartbeatAsk, PlayerHeartbeatAnswer>(_playerService.HandleHeartbeatAsync);

        //功能：（Game.PlayerService 定时任务 -> Game.PlayerActor）每 5 分钟检查脏标记并将 DbRole 落库。
        actorHandlerBinder.ProtoRequest<PlayerSaveProfileAsk, PlayerSaveProfileAnswer>(_playerService.HandleSaveProfileAsync);

        //功能：（Game.AccountActor -> Game.PlayerActor）正常下线时离图强制存盘并通知 Center 下线。
        actorHandlerBinder.ProtoRequest<PlayerOfflineAsk, PlayerOfflineAnswer>(_playerService.HandleOfflineAsync);

        //功能：（Game.MapActor / GameRpc -> Game.PlayerActor）向当前玩家加密连接透传下行 Protobuf 推送。
        actorHandlerBinder.ProtoRequest<PlayerPushForwardAsk, PlayerPushForwardAnswer>(_playerService.HandlePushForwardAsync);

        //功能：（Game.MapActor -> Game.PlayerActor）回投击杀怪物经验、金币、活跃度与任务/成就进度。
        actorHandlerBinder.ProtoRequest<PlayerKillMonsterRewardAsk, PlayerKillMonsterRewardAnswer>(_playerService.HandleKillMonsterRewardAsync);

        //功能：（Game.MapActor -> Game.PlayerActor）回投拾取地面战利品入包。
        actorHandlerBinder.ProtoRequest<PlayerPickDropItemAsk, PlayerPickDropItemAnswer>(_playerService.HandlePickDropItemAsync);

        //功能：（Game.MapActor -> Game.PlayerActor）回投副本或无尽爬塔通关奖励与榜单同步。
        actorHandlerBinder.ProtoRequest<PlayerDungeonClearRewardAsk, PlayerDungeonClearRewardAnswer>(_playerService.HandleDungeonClearRewardAsync);

        //功能：（Game.MapActor -> Game.PlayerActor）回投 1v1/3v3 竞技场胜负积分与荣誉结算。
        actorHandlerBinder.ProtoRequest<PlayerArenaSettleAsk, PlayerArenaSettleAnswer>(_playerService.HandleArenaSettleAsync);

        //功能：（Center 匹配成功 -> Game.PlayerActor）发起单库极简直连切服迁出流程。
        actorHandlerBinder.ProtoRequest<PlayerStartCrossTransferAsk, PlayerStartCrossTransferAnswer>(_playerService.HandleStartCrossTransferAsync);
    }
}
