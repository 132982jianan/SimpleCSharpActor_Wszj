using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.Modules.World
{
    /*
     功能：当前 3D 场景状态、分线信息、战斗属性同步、观摩详情与九宫格 AOI 实体表数据模型。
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
        public static int PkMode { get; set; }
        public static readonly Dictionary<long, MapEntityBrief> Entities = new Dictionary<long, MapEntityBrief>();
        public static List<MapLineInfo> AvailableLines { get; set; } = new List<MapLineInfo>();
        public static MapInspectPlayerResp LastInspectResult { get; set; }
        public static MapDungeonStatePush LatestDungeonState { get; set; }
        public static WorldBossStatusPush LatestBossStatus { get; set; }
        public static readonly Dictionary<int, SkillCooldownEntry> SkillCooldowns = new Dictionary<int, SkillCooldownEntry>();
        public static readonly Dictionary<int, long> SkillCooldownDurations = new Dictionary<int, long>();
        public static long DodgeReadyAtMillis { get; set; }
        public static long DodgeCooldownDurationMs { get; set; }
        public static readonly Dictionary<int, long> SelfAttrs = new Dictionary<int, long>();

        public static void SetSkillCooldown(int skillId, long readyAtMillis, long nowMillis, long fallbackDurationMs = 0L)
        {
            if (skillId <= 0 || readyAtMillis <= 0L)
            {
                return;
            }
            SkillCooldowns[skillId] = new SkillCooldownEntry
            {
                SkillId = skillId,
                ReadyAtMillis = readyAtMillis,
            };
            long remainMs = readyAtMillis - nowMillis;
            long durationMs = fallbackDurationMs > 0L ? fallbackDurationMs : remainMs;
            if (durationMs > 0L)
            {
                SkillCooldownDurations[skillId] = durationMs;
            }
        }

        public static void SetDodgeCooldown(long readyAtMillis, long nowMillis)
        {
            if (readyAtMillis <= 0L)
            {
                return;
            }
            DodgeReadyAtMillis = readyAtMillis;
            long remainMs = readyAtMillis - nowMillis;
            DodgeCooldownDurationMs = remainMs > 0L ? remainMs : 1500L;
        }

        public static void SetEntered(MapEnterResp enterResp)
        {
            InWorld = true;
            MapId = enterResp.MapId;
            MapInstanceId = enterResp.MapInstanceId;
            LineId = enterResp.LineId;
            IsCross = enterResp.IsCross;
            IsSafeZone = enterResp.IsSafeZone;
            SelfEntityId = enterResp.Self != null ? enterResp.Self.EntityId : 0L;
            if (enterResp.Self != null)
            {
                PkMode = enterResp.Self.PkMode;
            }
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
            PkMode = 0;
            Entities.Clear();
            AvailableLines.Clear();
            LastInspectResult = null;
            LatestDungeonState = null;
            LatestBossStatus = null;
            SkillCooldowns.Clear();
            SkillCooldownDurations.Clear();
            DodgeReadyAtMillis = 0L;
            DodgeCooldownDurationMs = 0L;
            SelfAttrs.Clear();
        }
    }
}
