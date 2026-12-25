using Center.Modules.Player;
using Center.Modules.Player.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>CenterPlayerMgrActor 邮箱消息绑定器</summary>
public sealed class CenterPlayerMgrActorHandler : IActorHandler
{
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<CenterPlayerMgrActor, CenterPlayerMgrActorId, CenterPlayerMgrActorState>();

        /*******************非玩家请求*******************/

        //功能：（Game -> Center.CenterPlayerMgrActor）登记玩家上线与当前所在节点路由。
        actorGroup.ProtoRequestSpawn<CenterPlayerOnlineAsk, CenterPlayerOnlineAnswer>((actor, onlineAsk, _) => _playerMgrService.HandlePlayerOnlineAsync(actor, onlineAsk));

        //功能：（Game -> Center.CenterPlayerMgrActor）更新玩家切服后的节点位置与战力等级摘要。
        actorGroup.ProtoRequestSpawn<CenterPlayerUpdateAsk, CenterPlayerUpdateAnswer>((actor, updateAsk, _) => _playerMgrService.HandlePlayerUpdateAsync(actor, updateAsk));

        //功能：（Game -> Center.CenterPlayerMgrActor）移除下线玩家的在线路由索引。
        actorGroup.ProtoRequestSpawn<CenterPlayerOfflineAsk, CenterPlayerOfflineAnswer>((actor, offlineAsk, _) => _playerMgrService.HandlePlayerOfflineAsync(actor, offlineAsk));

        //功能：（Game -> Center.CenterPlayerMgrActor）查询指定角色当前在线节点与社交归属。
        actorGroup.ProtoRequestSpawn<CenterQueryOnlineRoleAsk, CenterQueryOnlineRoleAnswer>((actor, queryAsk, _) => _playerMgrService.HandleQueryOnlineAsync(actor, queryAsk));
    }
}
