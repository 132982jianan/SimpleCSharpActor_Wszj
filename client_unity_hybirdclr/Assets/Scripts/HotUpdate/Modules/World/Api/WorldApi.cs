using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.World
{
    /*
     功能：3D 场景地图、AOI、移动、切图、分线、拾取、复活与战斗施法上行协议封装。
     */
    public static class WorldApi
    {
        public static bool EnterMap()
        {
            return NetClient.Send(new MapEnterReq());
        }

        public static bool Move(float posX, float posY, float posZ, float yaw, bool stopMove)
        {
            return NetClient.Send(new MapMoveReq
            {
                TargetPos = new Vector3Proto { X = posX, Y = posY, Z = posZ },
                Yaw = yaw,
                StopMove = stopMove,
            });
        }

        public static bool ChangeMap(int targetMapId, int portalId = 0)
        {
            return NetClient.Send(new MapChangeMapReq
            {
                TargetMapId = targetMapId,
                PortalId = portalId,
            });
        }

        public static bool GetLineList()
        {
            return NetClient.Send(new MapLineListReq());
        }

        public static bool SwitchLine(int targetLineId)
        {
            return NetClient.Send(new MapSwitchLineReq { TargetLineId = targetLineId });
        }

        public static bool PickItem(long dropEntityId)
        {
            return NetClient.Send(new MapPickItemReq { DropEntityId = dropEntityId });
        }

        public static bool Respawn(int respawnType = 1)
        {
            return NetClient.Send(new MapRespawnReq { RespawnType = respawnType });
        }

        public static bool UseSkill(int skillId, long targetEntityId, float posX, float posY, float posZ, float castYaw)
        {
            return NetClient.Send(new MapUseSkillReq
            {
                SkillId = skillId,
                TargetEntityId = targetEntityId,
                CastPos = new Vector3Proto { X = posX, Y = posY, Z = posZ },
                CastYaw = castYaw,
            });
        }

        public static bool DodgeRoll(float yaw)
        {
            return NetClient.Send(new MapDodgeRollReq { Yaw = yaw });
        }

        public static bool InterruptSkill()
        {
            return NetClient.Send(new MapInterruptSkillReq());
        }

        public static bool SetPkMode(int pkMode)
        {
            return NetClient.Send(new MapSetPkModeReq { PkMode = pkMode });
        }

        public static bool InspectPlayer(long targetRoleId)
        {
            return NetClient.Send(new MapInspectPlayerReq { TargetRoleId = targetRoleId });
        }
    }
}
