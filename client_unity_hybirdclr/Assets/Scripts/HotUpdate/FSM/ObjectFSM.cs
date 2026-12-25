using UnityEngine;

namespace SimpleRustActor.HotUpdate.FSM
{
    /*
     功能：远端实体（其他玩家/怪物/NPC/召唤物）状态机与 3D 位置朝向平滑插值控制器（参考 ObjectFSM）。
     */
    public sealed class ObjectFSM
    {
        public Vector3 CurrentPosition { get; private set; }
        public Vector3 TargetPosition { get; private set; }
        public float CurrentYaw { get; private set; }
        public float TargetYaw { get; private set; }
        public bool IsMoving { get; private set; }

        public ObjectFSM(Vector3 initialPosition, float initialYaw)
        {
            CurrentPosition = initialPosition;
            TargetPosition = initialPosition;
            CurrentYaw = initialYaw;
            TargetYaw = initialYaw;
            IsMoving = false;
        }

        public void SetNetworkTarget(Vector3 position, float yaw, bool moving)
        {
            TargetPosition = position;
            TargetYaw = yaw;
            IsMoving = moving;
        }

        public void Tick(float deltaTime)
        {
            CurrentPosition = Vector3.Lerp(CurrentPosition, TargetPosition, Mathf.Clamp01(deltaTime * 12f));
            CurrentYaw = Mathf.LerpAngle(CurrentYaw * Mathf.Rad2Deg, TargetYaw * Mathf.Rad2Deg, Mathf.Clamp01(deltaTime * 12f)) * Mathf.Deg2Rad;
        }
    }
}
