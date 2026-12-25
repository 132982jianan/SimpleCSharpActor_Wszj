using System.Collections.Generic;
using SimpleRustActor.HotUpdate.CombatFx;
using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.FSM;
using SimpleRustActor.HotUpdate.Modules.Chat;
using SimpleRustActor.HotUpdate.Modules.Clock;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using SimpleRustActor.HotUpdate.Scene3D;

namespace SimpleRustActor.HotUpdate.Modules.World
{
    /*
     功能：3D 场景进图、AOI 实体同步、位置纠偏、分线/PK/观摩、副本进度与战斗施法控制器。
     */
    public static class WorldCtrl
    {
        public static void Init()
        {
            EventBus.On(EventConst.SessionResetEvent, OnEventSessionReset);

            NetClient.AddMsgListener<MapEnterResp>(OnMsgMapEnterResp);
            NetClient.AddMsgListener<MapMoveResp>(OnMsgMapMoveResp);
            NetClient.AddMsgListener<MapChangeMapResp>(OnMsgMapChangeMapResp);
            NetClient.AddMsgListener<MapLineListResp>(OnMsgMapLineListResp);
            NetClient.AddMsgListener<MapSwitchLineResp>(OnMsgMapSwitchLineResp);
            NetClient.AddMsgListener<MapPickItemResp>(OnMsgMapPickItemResp);
            NetClient.AddMsgListener<MapRespawnResp>(OnMsgMapRespawnResp);
            NetClient.AddMsgListener<MapSetPkModeResp>(OnMsgMapSetPkModeResp);
            NetClient.AddMsgListener<MapInspectPlayerResp>(OnMsgMapInspectPlayerResp);
            NetClient.AddMsgListener<MapUseSkillResp>(OnMsgMapUseSkillResp);
            NetClient.AddMsgListener<MapDodgeRollResp>(OnMsgMapDodgeRollResp);
            NetClient.AddMsgListener<MapInterruptSkillResp>(OnMsgMapInterruptSkillResp);
            NetClient.AddMsgListener<MapSwitchPush>(OnMsgMapSwitchPush);
            NetClient.AddMsgListener<MapEntityEnterPush>(OnMsgEntityEnterPush);
            NetClient.AddMsgListener<MapEntityLeavePush>(OnMsgEntityLeavePush);
            NetClient.AddMsgListener<MapMovePush>(OnMsgMapMovePush);
            NetClient.AddMsgListener<MapCorrectPosPush>(OnMsgMapCorrectPosPush);
            NetClient.AddMsgListener<MapEntityStatPush>(OnMsgEntityStatPush);
            NetClient.AddMsgListener<MapPlayerDeadPush>(OnMsgPlayerDeadPush);
            NetClient.AddMsgListener<MapDungeonStatePush>(OnMsgMapDungeonStatePush);
            NetClient.AddMsgListener<MapSkillCastPush>(OnMsgSkillCastPush);
            NetClient.AddMsgListener<MapSkillEffectPush>(OnMsgSkillEffectPush);
            NetClient.AddMsgListener<MapBuffChangePush>(OnMsgBuffChangePush);
            NetClient.AddMsgListener<MapNumericSyncPush>(OnMsgNumericSyncPush);
            NetClient.AddMsgListener<MapSkillStatePush>(OnMsgSkillStatePush);
        }

        private static void OnEventSessionReset()
        {
            WorldModel.Clear();
            MmoSceneManager.UnloadScene();
        }

        private static void OnMsgMapEnterResp(MapEnterResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            WorldModel.SetEntered(resp);
            MmoSceneManager.LoadMapScene(resp);
            ChatApi.GetHistory(ChatModel.ActiveChannel);
            EventBus.Emit(EventConst.WorldEnteredEvent);
        }

        private static void OnMsgMapMoveResp(MapMoveResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
            }
        }

        private static void OnMsgMapChangeMapResp(MapChangeMapResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
            }
        }

        private static void OnMsgMapLineListResp(MapLineListResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            WorldModel.LineId = resp.CurrentLineId;
            WorldModel.AvailableLines = resp.Lines ?? new List<MapLineInfo>();
            EventBus.Emit(EventConst.WorldLinesUpdatedEvent);
        }

        private static void OnMsgMapSwitchLineResp(MapSwitchLineResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            ToastManager.Show($"已切换至第 {resp.TargetLineId} 分线", ToastKindConst.Ok);
        }

        private static void OnMsgMapPickItemResp(MapPickItemResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
            }
        }

        private static void OnMsgMapRespawnResp(MapRespawnResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
            }
        }

        private static void OnMsgMapSetPkModeResp(MapSetPkModeResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            WorldModel.PkMode = resp.PkMode;
            if (PlayerModel.Role != null)
            {
                PlayerModel.Role.PkMode = resp.PkMode;
            }
            string pkName = resp.PkMode == 0 ? "和平" : (resp.PkMode == 1 ? "队盟" : "全体");
            ToastManager.Show($"PK 模式已切换为：{pkName}", ToastKindConst.Ok);
            EventBus.Emit(EventConst.PlayerUpdatedEvent);
        }

        private static void OnMsgMapInspectPlayerResp(MapInspectPlayerResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            WorldModel.LastInspectResult = resp;
            EventBus.Emit(EventConst.InspectPlayerUpdatedEvent);
        }

        private static void OnMsgMapUseSkillResp(MapUseSkillResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            if (resp.SkillId > 0 && resp.ReadyAtMillis > 0L)
            {
                ClockModel.RefreshNow();
                cfg.SkillConfig skillCfg = ConfigManager.GetSkill(resp.SkillId);
                long cdMs = skillCfg != null ? skillCfg.CdMs : 0L;
                WorldModel.SetSkillCooldown(resp.SkillId, resp.ReadyAtMillis, ClockModel.ClockNow, cdMs);
            }
        }

        private static void OnMsgMapDodgeRollResp(MapDodgeRollResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            if (resp.ReadyAtMillis > 0L)
            {
                ClockModel.RefreshNow();
                WorldModel.SetDodgeCooldown(resp.ReadyAtMillis, ClockModel.ClockNow);
            }
        }

        private static void OnMsgMapInterruptSkillResp(MapInterruptSkillResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            ToastManager.Show("已取消当前施法", ToastKindConst.Info);
        }

        private static void OnMsgMapSwitchPush(MapSwitchPush _)
        {
            WorldApi.EnterMap();
        }

        private static void OnMsgEntityEnterPush(MapEntityEnterPush push)
        {
            if (push.Entities == null)
            {
                return;
            }
            for (int index = 0; index < push.Entities.Count; index++)
            {
                MapEntityBrief brief = push.Entities[index];
                WorldModel.Entities[brief.EntityId] = brief;
                MmoSceneManager.SpawnOrUpdateEntity(brief);
            }
            EventBus.Emit(EventConst.WorldEntitiesChangedEvent);
        }

        private static void OnMsgEntityLeavePush(MapEntityLeavePush push)
        {
            if (push.EntityIds == null)
            {
                return;
            }
            for (int index = 0; index < push.EntityIds.Count; index++)
            {
                long entityId = push.EntityIds[index];
                WorldModel.Entities.Remove(entityId);
                MmoSceneManager.RemoveEntity(entityId);
            }
            EventBus.Emit(EventConst.WorldEntitiesChangedEvent);
        }

        private static void OnMsgMapMovePush(MapMovePush push)
        {
            if (WorldModel.Entities.TryGetValue(push.EntityId, out MapEntityBrief brief) && push.Pos != null)
            {
                brief.Pos = push.Pos;
                brief.Yaw = push.Yaw;
            }
            MmoSceneManager.ApplyRemoteMove(push);
        }

        private static void OnMsgMapCorrectPosPush(MapCorrectPosPush push)
        {
            MmoSceneManager.ApplyServerCorrection(push.Pos, push.Yaw);
        }

        private static void OnMsgEntityStatPush(MapEntityStatPush push)
        {
            if (WorldModel.Entities.TryGetValue(push.EntityId, out MapEntityBrief brief))
            {
                brief.Hp = push.Hp;
                brief.MaxHp = push.MaxHp;
                brief.Mp = push.Mp;
                brief.MaxMp = push.MaxMp;
                brief.Level = push.Level;
                MmoSceneManager.SpawnOrUpdateEntity(brief);
            }
            EventBus.Emit(EventConst.WorldEntitiesChangedEvent);
        }

        private static void OnMsgPlayerDeadPush(MapPlayerDeadPush push)
        {
            MmoSceneManager.HostFsm.Transition(HostActionState.Dead);
            ToastManager.Show($"你被 {push.KillerName} 击败，正在自动回主城复活...", ToastKindConst.Error);
            WorldApi.Respawn(respawnType: 1);
        }

        private static void OnMsgMapDungeonStatePush(MapDungeonStatePush push)
        {
            WorldModel.LatestDungeonState = push;
            if (push.Stage == 3)
            {
                ToastManager.Show($"副本通关胜利！星级 {push.StarRating}★", ToastKindConst.Ok);
            }
            else if (push.Stage == 4)
            {
                ToastManager.Show("副本挑战失败", ToastKindConst.Error);
            }
            else if (push.Stage == 2 && push.CurrentWave > 0)
            {
                ToastManager.Show($"副本波次 {push.CurrentWave}/{push.TotalWaves} | 进度 {push.KilledMonsters}/{push.TargetMonsters}", ToastKindConst.Info);
            }
            EventBus.Emit(EventConst.DungeonProgressEvent, push);
        }

        private static void OnMsgSkillCastPush(MapSkillCastPush push)
        {
            MmoSceneManager.NotifySkillCast(push.CasterEntityId);
            if (push.Hits != null)
            {
                for (int index = 0; index < push.Hits.Count; index++)
                {
                    SkillHitEntry hit = push.Hits[index];
                    if (WorldModel.Entities.TryGetValue(hit.TargetEntityId, out MapEntityBrief brief))
                    {
                        brief.Hp = hit.RemainHp;
                        brief.Shield = hit.RemainShield;
                        MmoSceneManager.SpawnOrUpdateEntity(brief);
                    }
                }
            }
            CombatFxManager.PlaySkillCast(push);
            EventBus.Emit(EventConst.CombatSkillCastEvent, push);
        }

        private static void OnMsgSkillEffectPush(MapSkillEffectPush push)
        {
            if (push.Hits != null)
            {
                for (int index = 0; index < push.Hits.Count; index++)
                {
                    SkillHitEntry hit = push.Hits[index];
                    if (WorldModel.Entities.TryGetValue(hit.TargetEntityId, out MapEntityBrief brief))
                    {
                        brief.Hp = hit.RemainHp;
                        brief.Shield = hit.RemainShield;
                        MmoSceneManager.SpawnOrUpdateEntity(brief);
                    }
                }
            }
            CombatFxManager.PlaySkillEffect(push);
        }

        private static void OnMsgBuffChangePush(MapBuffChangePush push)
        {
            EventBus.Emit(EventConst.CombatBuffChangedEvent, push);
        }

        private static void OnMsgNumericSyncPush(MapNumericSyncPush push)
        {
            if (WorldModel.Entities.TryGetValue(push.EntityId, out MapEntityBrief brief))
            {
                brief.Shield = push.Shield;
                brief.StateFlags = push.StateFlags;
                brief.MoveSpeed = push.MoveSpeed;
            }
            if (push.EntityId == WorldModel.SelfEntityId && push.Attrs != null)
            {
                for (int index = 0; index < push.Attrs.Count; index++)
                {
                    IntPair pair = push.Attrs[index];
                    WorldModel.SelfAttrs[pair.Key] = pair.Value;
                }
            }
            EventBus.Emit(EventConst.WorldEntitiesChangedEvent);
        }

        private static void OnMsgSkillStatePush(MapSkillStatePush push)
        {
            if (push.States == null)
            {
                return;
            }
            ClockModel.RefreshNow();
            for (int index = 0; index < push.States.Count; index++)
            {
                SkillCooldownEntry entry = push.States[index];
                cfg.SkillConfig skillCfg = ConfigManager.GetSkill(entry.SkillId);
                long cdMs = skillCfg != null ? skillCfg.CdMs : 0L;
                WorldModel.SetSkillCooldown(entry.SkillId, entry.ReadyAtMillis, ClockModel.ClockNow, cdMs);
            }
        }
    }
}
