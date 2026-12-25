using SimpleRustActor.HotUpdate.CombatFx;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.FSM;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using SimpleRustActor.HotUpdate.Scene3D;

namespace SimpleRustActor.HotUpdate.Modules.World
{
    /*
     功能：3D 场景进图、AOI 实体同步、位置纠偏、技能释放与 Buff 变更控制器。
     */
    public static class WorldCtrl
    {
        public static void Init()
        {
            EventBus.On(EventConst.SessionResetEvent, OnEventSessionReset);

            NetClient.AddMsgListener<MapEnterResp>(OnMsgMapEnterResp);
            NetClient.AddMsgListener<MapSwitchPush>(OnMsgMapSwitchPush);
            NetClient.AddMsgListener<MapEntityEnterPush>(OnMsgEntityEnterPush);
            NetClient.AddMsgListener<MapEntityLeavePush>(OnMsgEntityLeavePush);
            NetClient.AddMsgListener<MapMovePush>(OnMsgMapMovePush);
            NetClient.AddMsgListener<MapCorrectPosPush>(OnMsgMapCorrectPosPush);
            NetClient.AddMsgListener<MapEntityStatPush>(OnMsgEntityStatPush);
            NetClient.AddMsgListener<MapPlayerDeadPush>(OnMsgPlayerDeadPush);
            NetClient.AddMsgListener<MapSkillCastPush>(OnMsgSkillCastPush);
            NetClient.AddMsgListener<MapSkillEffectPush>(OnMsgSkillEffectPush);
            NetClient.AddMsgListener<MapBuffChangePush>(OnMsgBuffChangePush);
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
            EventBus.Emit(EventConst.WorldEnteredEvent);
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
            CombatFxManager.PlaySkillEffect(push);
        }

        private static void OnMsgBuffChangePush(MapBuffChangePush push)
        {
            EventBus.Emit(EventConst.CombatBuffChangedEvent, push);
        }
    }
}
