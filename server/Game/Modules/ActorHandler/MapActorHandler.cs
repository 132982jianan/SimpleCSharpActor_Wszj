using Common.Actor;
using Common.Di;
using Common.Service;
using Game.Modules.Map;
using Game.Modules.Map.Actor;
using Rpc;

namespace Game.Modules.ActorHandler;

/// <summary>MapActor 邮箱消息绑定器（单一职责：一个场景操作严格对应一对独立命令）</summary>
public sealed class MapActorHandler : IActorHandler
{
    [Inject] private MapService _mapService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorHandlerBinder = actorManager.Serve<MapActor, MapActorId, MapActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Game.MapActor）玩家实体进入 3D 场景并返回九宫格 AOI 首帧快照。
        actorHandlerBinder.ProtoRequest<MapPlayerJoinAsk, MapPlayerJoinAnswer>(_mapService.HandlePlayerJoinAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）玩家离开 3D 场景并导出最新血蓝坐标与长效 Buff。
        actorHandlerBinder.ProtoRequest<MapPlayerLeaveAsk, MapPlayerLeaveAnswer>(_mapService.HandlePlayerLeaveAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）处理 3D 移动同步、速度防作弊校验与九宫格 AOI 扩散。
        actorHandlerBinder.ProtoRequest<MapMoveAsk, MapMoveAnswer>(_mapService.HandleMoveAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）执行四层战斗引擎技能施法、弹道与伤害结算。
        actorHandlerBinder.ProtoRequest<MapUseSkillAsk, MapUseSkillAnswer>(_mapService.HandleUseSkillAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）执行动作翻滚位移与短时无敌帧。
        actorHandlerBinder.ProtoRequest<MapDodgeRollAsk, MapDodgeRollAnswer>(_mapService.HandleDodgeRollAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）主动打断当前前摇或引导施法。
        actorHandlerBinder.ProtoRequest<MapInterruptSkillAsk, MapInterruptSkillAnswer>(_mapService.HandleInterruptSkillAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）校验掉落保护并拾取地面战利品。
        actorHandlerBinder.ProtoRequest<MapPickDropAsk, MapPickDropAnswer>(_mapService.HandlePickDropAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）处理回城复活或原地复活。
        actorHandlerBinder.ProtoRequest<MapRespawnAsk, MapRespawnAnswer>(_mapService.HandleRespawnAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）切换玩家场景 PK 模式（和平/队盟/全体）。
        actorHandlerBinder.ProtoRequest<MapSetPkModeAsk, MapSetPkModeAnswer>(_mapService.HandleSetPkModeAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）背包丢弃物品并在场景生成地面掉落实体。
        actorHandlerBinder.ProtoRequest<MapDropItemAsk, MapDropItemAnswer>(_mapService.HandleDropItemAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）广播九宫格附近频道聊天消息。
        actorHandlerBinder.ProtoRequest<MapNearbyChatAsk, MapNearbyChatAnswer>(_mapService.HandleNearbyChatAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）切换坐骑上马/下马并校验地图禁骑规则。
        actorHandlerBinder.ProtoRequest<MapMountToggleAsk, MapMountToggleAnswer>(_mapService.HandleMountToggleAsync);

        /*******************非玩家请求*******************/

        //功能：（Game.MapManager -> Game.MapActor）创建常驻公共图分线或动态副本实例。
        actorHandlerBinder.ProtoSpawn<MapInitAsk, MapInitAnswer>(_mapService.HandleInitAsync);

        //功能：（Game.MapManager 定时器 -> Game.MapActor）驱动 SceneScheduler、Buff、陷阱与怪物 AI。
        actorHandlerBinder.ProtoRequest<MapTickAsk, MapTickAnswer>(_mapService.HandleTickAsync);

        //功能：（Game.PlayerActor -> Game.MapActor）养成/穿装后同步基础属性快照并刷新战斗数值。
        actorHandlerBinder.ProtoRequest<MapSyncAttrsAsk, MapSyncAttrsAnswer>(_mapService.HandleSyncAttrsAsync);

        //功能：（Game.GmManager -> Game.MapActor）在玩家附近刷出指定配置怪物。
        actorHandlerBinder.ProtoRequest<MapGmSpawnMonsterAsk, MapGmSpawnMonsterAnswer>(_mapService.HandleGmSpawnMonsterAsync);

        //功能：（Game.GmManager / 消耗品 -> Game.MapActor）对玩家施加指定配置 Buff。
        actorHandlerBinder.ProtoRequest<MapGmAddBuffAsk, MapGmAddBuffAnswer>(_mapService.HandleGmAddBuffAsync);

        //功能：（Game.GmManager -> Game.MapActor）查询玩家当前场景实时战斗属性面板摘要。
        actorHandlerBinder.ProtoRequest<MapInspectStatsAsk, MapInspectStatsAnswer>(_mapService.HandleInspectStatsAsync);
    }
}
