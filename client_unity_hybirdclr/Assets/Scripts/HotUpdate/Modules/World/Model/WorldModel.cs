using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.Modules.World
{
    /*
     功能：当前 3D 场景状态、分线信息与九宫格 AOI 实体表数据模型。
     */
    public static class WorldModel
    {
        public static bool InWorld { get; set; }
        public static int MapId { get; set; }
        public static long MapInstanceId { get; set; }
        public static int LineId { get; set; }
        public static bool IsCross { get; set; }
        public static bool IsSafeZone { get; set; }
        public static long SelfEntityId { get; set; }
        public static readonly Dictionary<long, MapEntityBrief> Entities = new Dictionary<long, MapEntityBrief>();

        public static void SetEntered(MapEnterResp enterResp)
        {
            InWorld = true;
            MapId = enterResp.MapId;
            MapInstanceId = enterResp.MapInstanceId;
            LineId = enterResp.LineId;
            IsCross = enterResp.IsCross;
            IsSafeZone = enterResp.IsSafeZone;
            SelfEntityId = enterResp.Self != null ? enterResp.Self.EntityId : 0L;
            Entities.Clear();

            if (enterResp.Entities != null)
            {
                for (int index = 0; index < enterResp.Entities.Count; index++)
                {
                    MapEntityBrief brief = enterResp.Entities[index];
                    Entities[brief.EntityId] = brief;
                }
            }
        }

        public static MapEntityBrief FindNearestEntity(MapEntityType entityType, Vector3 origin, float maxDistance)
        {
            MapEntityBrief best = null;
            float bestDistSq = maxDistance * maxDistance;
            foreach (KeyValuePair<long, MapEntityBrief> pair in Entities)
            {
                MapEntityBrief entity = pair.Value;
                if (entity.EntityType != (int)entityType || entity.Pos == null)
                {
                    continue;
                }
                if (entityType == MapEntityType.EntityMonster && entity.Hp <= 0)
                {
                    continue;
                }
                Vector3 pos = new Vector3(entity.Pos.X, entity.Pos.Y, entity.Pos.Z);
                float distSq = (pos - origin).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = entity;
                }
            }
            return best;
        }

        public static void Clear()
        {
            InWorld = false;
            MapId = 0;
            MapInstanceId = 0L;
            LineId = 0;
            IsCross = false;
            IsSafeZone = false;
            SelfEntityId = 0L;
            Entities.Clear();
        }
    }
}
