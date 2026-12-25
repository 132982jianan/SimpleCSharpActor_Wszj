using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Modules.World;
using SimpleRustActor.HotUpdate.Proto;
using SimpleRustActor.HotUpdate.Scene3D;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.AutoFight
{
    /*
     功能：3D MMO 自动挂机战斗控制器（参考 work_wushen_client AutoFight）：
          自动扫描最近怪物/掉落物 -> 寻路靠近 -> 按冷却轮换释放职业技能 -> 自动拾取掉落。
     */
    public static class AutoFightController
    {
        public static bool Enabled { get; private set; }
        private static float _skillIntervalTimer;

        public static void Toggle()
        {
            Enabled = !Enabled;
            _skillIntervalTimer = 0f;
            ToastManager.Show(Enabled ? "已开启自动战斗" : "已关闭自动战斗", ToastKindConst.Info);
        }

        public static void Stop()
        {
            Enabled = false;
            _skillIntervalTimer = 0f;
        }

        public static void Tick(float deltaTime)
        {
            if (!Enabled || !WorldModel.InWorld)
            {
                return;
            }

            Vector3 selfPos = MmoSceneManager.SelfPosition;

            // 1. 优先拾取 3m 内的地面掉落物
            MapEntityBrief nearestDrop = WorldModel.FindNearestEntity(MapEntityType.EntityDrop, selfPos, 6f);
            if (nearestDrop != null && nearestDrop.Pos != null)
            {
                Vector3 dropPos = new Vector3(nearestDrop.Pos.X, nearestDrop.Pos.Y, nearestDrop.Pos.Z);
                Vector3 diff = dropPos - selfPos;
                if (diff.magnitude <= 2.5f)
                {
                    WorldApi.PickItem(nearestDrop.EntityId);
                }
                else
                {
                    MmoSceneManager.SetSelfMoveStep(diff, deltaTime);
                }
                return;
            }

            // 2. 扫描最近存活怪物
            MapEntityBrief nearestMonster = WorldModel.FindNearestEntity(MapEntityType.EntityMonster, selfPos, GameConst.AutoFightScanRadius);
            if (nearestMonster == null || nearestMonster.Pos == null)
            {
                return;
            }

            Vector3 monsterPos = new Vector3(nearestMonster.Pos.X, nearestMonster.Pos.Y, nearestMonster.Pos.Z);
            Vector3 toTarget = monsterPos - selfPos;
            if (toTarget.magnitude > 3.0f)
            {
                MmoSceneManager.SetSelfMoveStep(toTarget, deltaTime);
                return;
            }

            // 3. 在攻击距离内按节奏轮换施放已学会的主动技能
            _skillIntervalTimer += deltaTime;
            if (_skillIntervalTimer >= 0.85f)
            {
                _skillIntervalTimer = 0f;
                int primarySkillId = PlayerModel.GetPrimaryAttackSkillId();
                if (primarySkillId > 0)
                {
                    float castYaw = Mathf.Atan2(toTarget.x, toTarget.z);
                    WorldApi.UseSkill(primarySkillId, nearestMonster.EntityId, monsterPos.x, monsterPos.y, monsterPos.z, castYaw);
                }
            }
        }
    }
}
