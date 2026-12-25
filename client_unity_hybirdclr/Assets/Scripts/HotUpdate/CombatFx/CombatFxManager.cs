using System;
using System.Collections.Generic;
using cfg;
using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Proto;
using SimpleRustActor.HotUpdate.Scene3D;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.CombatFx
{
    /*
     功能：3D 动作战斗特效与飘字调度器（按 14 类 fxType 差异化构建旋风三段高速刀光/粒子、弧形剑气、冲锋残影、战吼音波、弹道拖尾、雷霆闪电链、寒冰冰刺、穿云射线与 3D 伤害飘字）。
     */
    public static class CombatFxManager
    {
        private sealed class ActiveFx
        {
            public GameObject FxObject;
            public Transform FollowTarget;
            public Vector3 FollowOffset;
            public float ElapsedSeconds;
            public float TotalSeconds;
            public Action<ActiveFx, float> OnTick;
        }

        private static readonly List<ActiveFx> ActiveFxList = new List<ActiveFx>();
        private static Material _sharedLineMaterial;

        public static void PlaySkillCast(MapSkillCastPush castPush)
        {
            if (castPush == null) return;

            SkillConfig skillCfg = ConfigManager.GetSkill(castPush.SkillId);
            string fxType = !string.IsNullOrEmpty(castPush.FxType)
                ? castPush.FxType
                : (skillCfg != null ? skillCfg.FxType : "slash");
            int profession = skillCfg != null ? skillCfg.Profession : 1;

            Transform casterTf = MmoSceneManager.TryGetEntityTransform(castPush.CasterEntityId);
            Vector3 casterPos = casterTf != null
                ? casterTf.position
                : (castPush.CastPos != null ? ToVec3(castPush.CastPos) : MmoSceneManager.SelfPosition);
            Vector3 targetPos = castPush.CastPos != null ? ToVec3(castPush.CastPos) : casterPos;
            float yawDeg = castPush.CastYaw * Mathf.Rad2Deg;

            switch (fxType)
            {
                case "slash":
                    SpawnSlashArcFx(casterPos, yawDeg, profession, castPush.SkillId == 1012 || castPush.SkillId == 3005);
                    break;
                case "dash":
                    SpawnDashBurstFx(casterPos, targetPos, profession);
                    break;
                case "zone":
                    // 旋风烈斩等持续区域由 PlaySkillEffect 挂载高能旋风刀光，此处仅补一瞬起手爆发光环
                    SpawnExpandingRingFx(casterPos + Vector3.up * 0.18f, 0.8f, 3.8f, new Color(1.0f, 0.55f, 0.12f, 0.95f), 0.35f, 0.22f);
                    break;
                case "buff":
                    SpawnBuffAuraFx(casterTf, casterPos, profession);
                    break;
                case "blink":
                    SpawnBlinkFx(casterPos, targetPos);
                    break;
                case "ring":
                    SpawnFrostRingFx(casterPos, 4.8f);
                    break;
                case "channel":
                    SpawnHolyChannelFx(casterTf, casterPos, 1.4f);
                    break;
                case "sector":
                    SpawnSectorSweepFx(casterPos, yawDeg, profession == 3 ? new Color(0.28f, 0.95f, 0.35f, 0.92f) : new Color(1.0f, 0.36f, 0.10f, 0.95f));
                    break;
                case "burst":
                    SpawnBloodBurstFx(targetPos);
                    break;
                case "line":
                    SpawnPiercingLineFx(casterPos, yawDeg);
                    break;
                case "summon":
                    SpawnSummonCircleFx(targetPos);
                    break;
                case "projectile":
                case "trap":
                case "chain":
                    SpawnCastMuzzleSpark(casterPos + Vector3.up * 1.15f, ResolveProfessionColor(profession));
                    break;
                default:
                    SpawnSlashArcFx(casterPos, yawDeg, profession, heavy: false);
                    break;
            }

            SpawnHitPopups(castPush.Hits);
        }

        public static void PlaySkillEffect(MapSkillEffectPush effectPush)
        {
            if (effectPush == null) return;

            SkillConfig skillCfg = ConfigManager.GetSkill(effectPush.SkillId);
            int profession = skillCfg != null ? skillCfg.Profession : 1;
            Vector3 startPos = effectPush.StartPos != null ? ToVec3(effectPush.StartPos) : MmoSceneManager.SelfPosition;
            Vector3 endPos = effectPush.EndPos != null ? ToVec3(effectPush.EndPos) : startPos;
            float duration = Mathf.Clamp(effectPush.DurationMs / 1000f, 0.35f, 5.0f);
            float radius = Mathf.Max(2.2f, effectPush.Radius);
            Transform casterTf = MmoSceneManager.TryGetEntityTransform(effectPush.CasterEntityId);

            switch (effectPush.EffectKind)
            {
                case "zone":
                    // 旋风烈斩 (1003) 等持续跟随区域：高速旋转三段炽焰旋风刀光 + 空心脉冲环 + 龙卷粒子
                    SpawnWhirlwindFx(casterTf, endPos, radius, duration, profession);
                    break;
                case "zone_tick":
                case "buff_tick":
                case "projectile_hit":
                case "windup_hit":
                    // 每跳命中/弹道命中/前摇命中仅触发受击火花与飘字，不重复叠加完整大特效
                    SpawnCastMuzzleSpark(endPos + Vector3.up * 1.0f, ResolveProfessionColor(profession));
                    break;
                case "trap_trigger":
                case "buff_expire_explode":
                    SpawnBloodBurstFx(endPos);
                    break;
                case "projectile":
                    SpawnProjectileFx(startPos, endPos, Mathf.Clamp(duration, 0.25f, 1.2f), effectPush.SkillId, profession);
                    break;
                case "dash":
                    SpawnDashBurstFx(startPos, endPos, profession);
                    break;
                case "chain":
                    SpawnLightningChainFx(effectPush.CasterEntityId, startPos, effectPush.ChainTargets, endPos);
                    break;
                case "trap":
                    SpawnTrapRuneFx(endPos, radius, duration);
                    break;
                case "channel_tick":
                    SpawnHolyChannelFx(casterTf, endPos, 0.55f);
                    break;
                case "channel_end":
                    SpawnExpandingRingFx(endPos + Vector3.up * 0.2f, 0.6f, radius, new Color(1.0f, 0.92f, 0.45f, 0.95f), 0.45f, 0.25f);
                    break;
                default:
                    SpawnExpandingRingFx(endPos + Vector3.up * 0.16f, 0.5f, radius, ResolveProfessionColor(profession), duration, 0.22f);
                    break;
            }

            SpawnHitPopups(effectPush.Hits);
        }

        public static void Tick(float deltaTime)
        {
            for (int index = ActiveFxList.Count - 1; index >= 0; index--)
            {
                ActiveFx item = ActiveFxList[index];
                item.ElapsedSeconds += deltaTime;
                if (item.ElapsedSeconds >= item.TotalSeconds || item.FxObject == null)
                {
                    if (item.FxObject != null)
                    {
                        UnityEngine.Object.Destroy(item.FxObject);
                    }
                    ActiveFxList.RemoveAt(index);
                    continue;
                }

                if (item.FollowTarget != null)
                {
                    item.FxObject.transform.position = item.FollowTarget.position + item.FollowOffset;
                }
                item.OnTick?.Invoke(item, deltaTime);
            }
        }

        public static void ClearAll()
        {
            for (int index = 0; index < ActiveFxList.Count; index++)
            {
                if (ActiveFxList[index].FxObject != null)
                {
                    UnityEngine.Object.Destroy(ActiveFxList[index].FxObject);
                }
            }
            ActiveFxList.Clear();
        }

        // ==================== 1. 旋风烈斩：高速旋转 3D 炽焰刀光旋风 + 空心脉动风环 + 龙卷火花 ====================
        private static void SpawnWhirlwindFx(Transform casterTf, Vector3 fallbackPos, float radius, float duration, int profession)
        {
            GameObject root = new GameObject("[Fx_Whirlwind]");
            root.transform.position = casterTf != null ? casterTf.position : fallbackPos;

            Color primaryColor = profession == 1 ? new Color(1.0f, 0.56f, 0.10f, 0.96f) : new Color(0.55f, 0.85f, 1.0f, 0.96f);
            Color coreColor = new Color(1.0f, 0.92f, 0.45f, 0.98f);
            Color ringColor = new Color(1.0f, 0.34f, 0.08f, 0.85f);

            // 3 层倾斜高速旋转弧形刀光（上下错层，极具立体打击感）
            Transform bladeRig = new GameObject("BladeRig").transform;
            bladeRig.SetParent(root.transform, false);
            LineRenderer[] bladeArcs = new LineRenderer[3];
            float[] heights = { 0.65f, 1.12f, 1.58f };
            float[] radii = { radius * 0.86f, radius * 1.02f, radius * 0.72f };
            float[] tilts = { 10f, -8f, 14f };

            for (int index = 0; index < 3; index++)
            {
                GameObject arcObj = new GameObject($"BladeArc_{index}");
                arcObj.transform.SetParent(bladeRig, false);
                arcObj.transform.localPosition = new Vector3(0f, heights[index], 0f);
                arcObj.transform.localRotation = Quaternion.Euler(tilts[index], index * 120f, 0f);
                bladeArcs[index] = CreateArcLine(
                    arcObj,
                    radii[index],
                    startAngleDeg: -105f,
                    endAngleDeg: 105f,
                    segments: 20,
                    startWidth: 0.06f,
                    endWidth: 0.42f,
                    startColor: new Color(primaryColor.r, primaryColor.g, primaryColor.b, 0.08f),
                    endColor: index == 1 ? coreColor : primaryColor);
            }

            // 外圈与内圈空心风环（彻底告别实心紫色大饼）
            LineRenderer outerRing = CreateCircleLine(root.transform, "OuterWindRing", radius, 0.14f, 0.16f, ringColor);
            LineRenderer innerRing = CreateCircleLine(root.transform, "InnerWindRing", radius * 0.58f, 0.22f, 0.10f, coreColor);

            // 龙卷上升炽焰火花粒子
            CreateBurstParticles(root.transform, Vector3.up * 0.7f, primaryColor, coreColor, count: 28, speed: 3.6f, life: 0.65f, loop: true, radius: radius * 0.65f);

            Transform visualBody = casterTf != null ? casterTf.Find("VisualBody") : null;
            RegisterFx(root, duration, casterTf, Vector3.zero, (fx, dt) =>
            {
                float progress = fx.ElapsedSeconds / fx.TotalSeconds;
                float fade = progress > 0.82f ? Mathf.Clamp01((1f - progress) / 0.18f) : 1f;

                bladeRig.Rotate(Vector3.up, 980f * dt, Space.Self);
                outerRing.transform.Rotate(Vector3.up, -260f * dt, Space.Self);
                innerRing.transform.Rotate(Vector3.up, 420f * dt, Space.Self);

                float pulse = 1f + Mathf.Sin(fx.ElapsedSeconds * 16f) * 0.06f;
                outerRing.transform.localScale = new Vector3(pulse, 1f, pulse);

                if (visualBody != null)
                {
                    visualBody.Rotate(Vector3.up, 1080f * dt, Space.Self);
                }

                if (fade < 0.99f)
                {
                    SetLineAlpha(outerRing, ringColor, fade * 0.85f);
                    SetLineAlpha(innerRing, coreColor, fade * 0.95f);
                    for (int idx = 0; idx < bladeArcs.Length; idx++)
                    {
                        SetLineAlpha(bladeArcs[idx], primaryColor, fade);
                    }
                    if (visualBody != null && progress > 0.94f)
                    {
                        visualBody.localRotation = Quaternion.identity;
                    }
                }
            });
        }

        // ==================== 2. 烈焰横斩 / 影刃连击 / 终结斩：前方 140° 发光月牙剑气 ====================
        private static void SpawnSlashArcFx(Vector3 casterPos, float yawDeg, int profession, bool heavy)
        {
            GameObject root = new GameObject("[Fx_Slash]");
            root.transform.position = casterPos + Vector3.up * 1.15f;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            Color slashStart = profession == 3 ? new Color(0.75f, 0.10f, 0.45f, 0.12f) : new Color(1.0f, 0.30f, 0.05f, 0.12f);
            Color slashEnd = profession == 3 ? new Color(1.0f, 0.32f, 0.55f, 0.98f) : new Color(1.0f, 0.88f, 0.32f, 0.98f);
            float radius = heavy ? 3.2f : 2.35f;

            Transform arcPivot = new GameObject("ArcPivot").transform;
            arcPivot.SetParent(root.transform, false);
            arcPivot.localRotation = Quaternion.Euler(heavy ? 18f : -12f, -65f, 0f);

            LineRenderer mainArc = CreateArcLine(arcPivot.gameObject, radius, -55f, 55f, 18, 0.08f, heavy ? 0.55f : 0.34f, slashStart, slashEnd);
            LineRenderer crossArc = null;
            if (heavy)
            {
                GameObject crossObj = new GameObject("CrossArc");
                crossObj.transform.SetParent(arcPivot, false);
                crossObj.transform.localRotation = Quaternion.Euler(-22f, 0f, 0f);
                crossArc = CreateArcLine(crossObj, radius * 1.08f, -60f, 60f, 18, 0.06f, 0.44f, slashStart, Color.white);
            }

            CreateBurstParticles(root.transform, Vector3.forward * (radius * 0.7f), slashEnd, slashStart, count: heavy ? 22 : 12, speed: 4.5f, life: 0.32f, loop: false, radius: 0.5f);

            RegisterFx(root, heavy ? 0.38f : 0.28f, null, Vector3.zero, (fx, dt) =>
            {
                float progress = fx.ElapsedSeconds / fx.TotalSeconds;
                arcPivot.Rotate(Vector3.up, 420f * dt, Space.Self);
                float alpha = 1f - progress;
                SetLineAlpha(mainArc, slashEnd, alpha);
                if (crossArc != null) SetLineAlpha(crossArc, Color.white, alpha);
            });
        }

        // ==================== 3. 野蛮冲锋 / 暗影突袭：残影冲刺光带 + 落点震地冲击环 ====================
        private static void SpawnDashBurstFx(Vector3 startPos, Vector3 endPos, int profession)
        {
            Color dashColor = profession == 3 ? new Color(0.85f, 0.18f, 0.95f, 0.95f) : new Color(1.0f, 0.65f, 0.16f, 0.95f);

            GameObject trailObj = new GameObject("[Fx_DashTrail]");
            LineRenderer line = CreateSegmentLine(
                trailObj,
                startPos + Vector3.up * 1.0f,
                endPos + Vector3.up * 1.0f,
                0.55f,
                0.18f,
                new Color(dashColor.r, dashColor.g, dashColor.b, 0.15f),
                dashColor);

            RegisterFx(trailObj, 0.42f, null, Vector3.zero, (fx, _) =>
            {
                float alpha = 1f - (fx.ElapsedSeconds / fx.TotalSeconds);
                SetLineAlpha(line, dashColor, alpha);
            });

            SpawnExpandingRingFx(endPos + Vector3.up * 0.16f, 0.6f, 4.0f, dashColor, 0.45f, 0.32f);
            GameObject sparkObj = new GameObject("[Fx_DashSparks]");
            sparkObj.transform.position = endPos + Vector3.up * 0.4f;
            CreateBurstParticles(sparkObj.transform, Vector3.zero, dashColor, Color.white, count: 24, speed: 5.5f, life: 0.45f, loop: false, radius: 0.6f);
            RegisterFx(sparkObj, 0.55f, null, Vector3.zero, null);
        }

        // ==================== 4. 战吼嘲讽 / 金钟守护：双重扩张金色音波环 + 升腾战意光柱 ====================
        private static void SpawnBuffAuraFx(Transform casterTf, Vector3 casterPos, int profession)
        {
            Color buffColor = profession == 1 ? new Color(1.0f, 0.80f, 0.18f, 0.96f) : new Color(0.32f, 0.90f, 1.0f, 0.96f);
            SpawnExpandingRingFx(casterPos + Vector3.up * 0.2f, 0.7f, 6.2f, buffColor, 0.55f, 0.28f);
            SpawnExpandingRingFx(casterPos + Vector3.up * 0.8f, 0.5f, 4.4f, Color.white, 0.45f, 0.16f);

            GameObject auraRoot = new GameObject("[Fx_BuffAura]");
            auraRoot.transform.position = casterPos;
            LineRenderer halo = CreateCircleLine(auraRoot.transform, "Halo", 1.15f, 1.8f, 0.10f, buffColor);
            CreateBurstParticles(auraRoot.transform, Vector3.up * 0.5f, buffColor, Color.white, count: 22, speed: 3.2f, life: 0.75f, loop: false, radius: 1.0f);

            RegisterFx(auraRoot, 0.95f, casterTf, Vector3.zero, (fx, dt) =>
            {
                float progress = fx.ElapsedSeconds / fx.TotalSeconds;
                halo.transform.Rotate(Vector3.up, 260f * dt, Space.Self);
                halo.transform.localPosition = new Vector3(0f, 0.6f + progress * 1.9f, 0f);
                SetLineAlpha(halo, buffColor, 1f - progress);
            });
        }

        // ==================== 5. 弹道技能（火球 / 奥术飞弹 / 疾风箭）：发光飞行球体 + 拖尾 + 命中爆裂 ====================
        private static void SpawnProjectileFx(Vector3 startPos, Vector3 endPos, float duration, int skillId, int profession)
        {
            Color projColor = skillId == 2002
                ? new Color(1.0f, 0.36f, 0.08f, 1f)
                : (profession == 4 ? new Color(0.35f, 0.95f, 0.45f, 1f) : new Color(0.32f, 0.78f, 1.0f, 1f));

            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "[Fx_Projectile]";
            orb.transform.position = startPos + Vector3.up * 1.2f;
            orb.transform.localScale = Vector3.one * (skillId == 2002 ? 0.55f : 0.38f);
            StripColliderAndGlow(orb, projColor);

            TrailRenderer trail = orb.AddComponent<TrailRenderer>();
            trail.time = 0.25f;
            trail.startWidth = 0.34f;
            trail.endWidth = 0.02f;
            trail.material = GetLineMaterial();
            trail.startColor = projColor;
            trail.endColor = new Color(projColor.r, projColor.g, projColor.b, 0f);

            Vector3 from = startPos + Vector3.up * 1.2f;
            Vector3 to = endPos + Vector3.up * 1.1f;
            bool exploded = false;

            RegisterFx(orb, duration + 0.12f, null, Vector3.zero, (fx, _) =>
            {
                float t = Mathf.Clamp01(fx.ElapsedSeconds / duration);
                fx.FxObject.transform.position = Vector3.Lerp(from, to, t);
                if (t >= 0.98f && !exploded)
                {
                    exploded = true;
                    SpawnExpandingRingFx(endPos + Vector3.up * 0.25f, 0.4f, 2.2f, projColor, 0.32f, 0.20f);
                }
            });
        }

        // ==================== 6. 寒冰星环：扩散冰霜光环 + 8 根放射冰刺 ====================
        private static void SpawnFrostRingFx(Vector3 center, float radius)
        {
            Color iceColor = new Color(0.38f, 0.90f, 1.0f, 0.96f);
            SpawnExpandingRingFx(center + Vector3.up * 0.2f, 0.6f, radius, iceColor, 0.6f, 0.28f);

            GameObject root = new GameObject("[Fx_FrostSpikes]");
            root.transform.position = center;
            for (int index = 0; index < 8; index++)
            {
                float rad = index * Mathf.PI * 2f / 8f;
                GameObject spike = GameObject.CreatePrimitive(PrimitiveType.Cube);
                spike.transform.SetParent(root.transform, false);
                spike.transform.localPosition = new Vector3(Mathf.Sin(rad) * 2.2f, 0.65f, Mathf.Cos(rad) * 2.2f);
                spike.transform.localRotation = Quaternion.Euler(18f, index * 45f, 0f);
                spike.transform.localScale = new Vector3(0.24f, 1.45f, 0.24f);
                StripColliderAndGlow(spike, iceColor);
            }
            CreateBurstParticles(root.transform, Vector3.up * 0.6f, iceColor, Color.white, count: 24, speed: 4.2f, life: 0.55f, loop: false, radius: 1.8f);
            RegisterFx(root, 0.65f, null, Vector3.zero, (fx, _) =>
            {
                float progress = fx.ElapsedSeconds / fx.TotalSeconds;
                float s = 1f + progress * 0.7f;
                fx.FxObject.transform.localScale = new Vector3(s, Mathf.Max(0.05f, 1f - progress * 0.85f), s);
            });
        }

        // ==================== 7. 空间闪现 / 圣光引导 / 扇形 / 血印引爆 / 穿云箭 / 陷阱 / 闪电链 / 召唤 ====================
        private static void SpawnBlinkFx(Vector3 fromPos, Vector3 toPos)
        {
            Color arcane = new Color(0.45f, 0.75f, 1.0f, 0.95f);
            SpawnExpandingRingFx(fromPos + Vector3.up * 0.3f, 2.2f, 0.2f, arcane, 0.30f, 0.18f);
            SpawnExpandingRingFx(toPos + Vector3.up * 0.3f, 0.3f, 2.6f, Color.white, 0.35f, 0.22f);
        }

        private static void SpawnHolyChannelFx(Transform casterTf, Vector3 pos, float duration)
        {
            Color holyGold = new Color(1.0f, 0.92f, 0.42f, 0.92f);
            GameObject root = new GameObject("[Fx_HolyChannel]");
            root.transform.position = pos;
            LineRenderer beam = CreateSegmentLine(root, Vector3.zero, Vector3.up * 7.5f, 0.85f, 0.25f, holyGold, new Color(1f, 0.98f, 0.75f, 0.05f));
            beam.useWorldSpace = false;
            LineRenderer halo = CreateCircleLine(root.transform, "HolyHalo", 1.8f, 0.16f, 0.14f, holyGold);
            CreateBurstParticles(root.transform, Vector3.up * 0.5f, holyGold, Color.white, count: 18, speed: 3.0f, life: 0.6f, loop: false, radius: 1.2f);
            RegisterFx(root, duration, casterTf, Vector3.zero, (fx, dt) =>
            {
                float alpha = 1f - (fx.ElapsedSeconds / fx.TotalSeconds);
                halo.transform.Rotate(Vector3.up, 180f * dt, Space.Self);
                SetLineAlpha(beam, holyGold, alpha * 0.85f);
                SetLineAlpha(halo, holyGold, alpha);
            });
        }

        private static void SpawnSectorSweepFx(Vector3 casterPos, float yawDeg, Color color)
        {
            GameObject root = new GameObject("[Fx_Sector]");
            root.transform.position = casterPos + Vector3.up * 0.45f;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            GameObject arc1Obj = new GameObject("Arc1");
            arc1Obj.transform.SetParent(root.transform, false);
            GameObject arc2Obj = new GameObject("Arc2");
            arc2Obj.transform.SetParent(root.transform, false);
            LineRenderer arc1 = CreateArcLine(arc1Obj, 2.2f, -48f, 48f, 16, 0.26f, 0.26f, color, color);
            LineRenderer arc2 = CreateArcLine(arc2Obj, 4.2f, -48f, 48f, 18, 0.34f, 0.34f, color, Color.white);
            CreateBurstParticles(root.transform, Vector3.forward * 2.4f, color, Color.white, count: 22, speed: 5.5f, life: 0.45f, loop: false, radius: 1.2f);
            RegisterFx(root, 0.45f, null, Vector3.zero, (fx, _) =>
            {
                float progress = fx.ElapsedSeconds / fx.TotalSeconds;
                float scale = 0.7f + progress * 0.65f;
                fx.FxObject.transform.localScale = Vector3.one * scale;
                SetLineAlpha(arc1, color, 1f - progress);
                SetLineAlpha(arc2, color, 1f - progress);
            });
        }

        private static void SpawnBloodBurstFx(Vector3 center)
        {
            Color crimson = new Color(0.96f, 0.14f, 0.22f, 0.96f);
            SpawnExpandingRingFx(center + Vector3.up * 0.25f, 0.4f, 4.2f, crimson, 0.42f, 0.36f);
            GameObject spark = new GameObject("[Fx_BloodBurst]");
            spark.transform.position = center + Vector3.up * 0.8f;
            CreateBurstParticles(spark.transform, Vector3.zero, crimson, new Color(1f, 0.45f, 0.2f), count: 28, speed: 6.2f, life: 0.48f, loop: false, radius: 0.4f);
            RegisterFx(spark, 0.55f, null, Vector3.zero, null);
        }

        private static void SpawnPiercingLineFx(Vector3 casterPos, float yawDeg)
        {
            Color windGreen = new Color(0.32f, 1.0f, 0.62f, 0.96f);
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 start = casterPos + Vector3.up * 1.15f;
            Vector3 end = start + rot * Vector3.forward * 14f;
            GameObject obj = new GameObject("[Fx_PiercingLine]");
            LineRenderer beam = CreateSegmentLine(obj, start, end, 0.42f, 0.12f, Color.white, windGreen);
            RegisterFx(obj, 0.38f, null, Vector3.zero, (fx, _) =>
            {
                float alpha = 1f - (fx.ElapsedSeconds / fx.TotalSeconds);
                SetLineAlpha(beam, windGreen, alpha);
            });
        }

        private static void SpawnTrapRuneFx(Vector3 pos, float radius, float duration)
        {
            Color trapColor = new Color(1.0f, 0.42f, 0.12f, 0.9f);
            GameObject root = new GameObject("[Fx_TrapRune]");
            root.transform.position = pos;
            LineRenderer ring = CreateCircleLine(root.transform, "TrapRing", radius * 0.85f, 0.12f, 0.12f, trapColor);
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.transform.SetParent(root.transform, false);
            core.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            core.transform.localScale = Vector3.one * 0.36f;
            StripColliderAndGlow(core, trapColor);
            RegisterFx(root, duration, null, Vector3.zero, (fx, dt) =>
            {
                ring.transform.Rotate(Vector3.up, 90f * dt, Space.Self);
                float pulse = 0.88f + Mathf.Sin(fx.ElapsedSeconds * 8f) * 0.12f;
                core.transform.localScale = Vector3.one * (0.36f * pulse);
            });
        }

        private static void SpawnLightningChainFx(long casterId, Vector3 startPos, List<long> chainTargets, Vector3 fallbackEnd)
        {
            Color electric = new Color(0.42f, 0.88f, 1.0f, 1f);
            List<Vector3> points = new List<Vector3> { startPos + Vector3.up * 1.25f };
            if (chainTargets != null && chainTargets.Count > 0)
            {
                for (int index = 0; index < chainTargets.Count; index++)
                {
                    if (MmoSceneManager.TryGetEntityPosition(chainTargets[index], out Vector3 targetPos))
                    {
                        points.Add(targetPos + Vector3.up * 1.15f);
                    }
                }
            }
            if (points.Count == 1)
            {
                points.Add(fallbackEnd + Vector3.up * 1.15f);
            }

            GameObject obj = new GameObject("[Fx_LightningChain]");
            LineRenderer line = obj.AddComponent<LineRenderer>();
            line.material = GetLineMaterial();
            line.startWidth = 0.22f;
            line.endWidth = 0.14f;
            line.startColor = Color.white;
            line.endColor = electric;
            line.useWorldSpace = true;

            List<Vector3> jagged = new List<Vector3>();
            for (int seg = 0; seg < points.Count - 1; seg++)
            {
                Vector3 a = points[seg];
                Vector3 b = points[seg + 1];
                const int subSteps = 5;
                for (int step = 0; step <= subSteps; step++)
                {
                    float t = step / (float)subSteps;
                    Vector3 pt = Vector3.Lerp(a, b, t);
                    if (step > 0 && step < subSteps)
                    {
                        pt += new Vector3(UnityEngine.Random.Range(-0.45f, 0.45f), UnityEngine.Random.Range(-0.25f, 0.35f), UnityEngine.Random.Range(-0.45f, 0.45f));
                    }
                    jagged.Add(pt);
                }
            }
            line.positionCount = jagged.Count;
            line.SetPositions(jagged.ToArray());

            RegisterFx(obj, 0.35f, null, Vector3.zero, (fx, _) =>
            {
                float alpha = 1f - (fx.ElapsedSeconds / fx.TotalSeconds);
                SetLineAlpha(line, electric, alpha);
            });
        }

        private static void SpawnSummonCircleFx(Vector3 center)
        {
            Color emerald = new Color(0.22f, 0.95f, 0.56f, 0.95f);
            SpawnExpandingRingFx(center + Vector3.up * 0.15f, 0.5f, 3.0f, emerald, 0.75f, 0.22f);
            GameObject spark = new GameObject("[Fx_SummonSparks]");
            spark.transform.position = center + Vector3.up * 0.4f;
            CreateBurstParticles(spark.transform, Vector3.zero, emerald, Color.white, count: 24, speed: 3.6f, life: 0.7f, loop: false, radius: 1.4f);
            RegisterFx(spark, 0.8f, null, Vector3.zero, null);
        }

        private static void SpawnCastMuzzleSpark(Vector3 pos, Color color)
        {
            GameObject spark = new GameObject("[Fx_Muzzle]");
            spark.transform.position = pos;
            CreateBurstParticles(spark.transform, Vector3.zero, color, Color.white, count: 10, speed: 3.2f, life: 0.25f, loop: false, radius: 0.3f);
            RegisterFx(spark, 0.32f, null, Vector3.zero, null);
        }

        // ==================== 3D 浮动伤害 / 暴击 / 治疗飘字 ====================
        private static void SpawnHitPopups(List<SkillHitEntry> hits)
        {
            if (hits == null) return;
            for (int index = 0; index < hits.Count; index++)
            {
                SkillHitEntry hit = hits[index];
                Vector3 pos = MmoSceneManager.TryGetEntityPosition(hit.TargetEntityId, out Vector3 targetPos)
                    ? targetPos + Vector3.up * 2.5f
                    : MmoSceneManager.SelfPosition + Vector3.up * 2.6f;

                if (hit.Damage > 0)
                {
                    string prefix = hit.Crit ? "暴击 -" : (hit.BackAttack ? "背击 -" : "-");
                    Color textColor = hit.Crit ? new Color(1.0f, 0.82f, 0.14f) : new Color(1.0f, 0.34f, 0.26f);
                    SpawnFloatingText(pos, $"{prefix}{hit.Damage}", textColor, hit.Crit ? 1.35f : 1.0f);
                }
                else if (hit.Heal > 0)
                {
                    SpawnFloatingText(pos, $"+{hit.Heal}", new Color(0.28f, 0.96f, 0.48f), 1.05f);
                }
                else if (hit.Immune)
                {
                    SpawnFloatingText(pos, "免疫", new Color(0.55f, 0.88f, 1.0f), 1.0f);
                }
                else if (hit.Dodge)
                {
                    SpawnFloatingText(pos, "闪避", new Color(0.82f, 0.88f, 0.96f), 1.0f);
                }
            }
        }

        private static void SpawnFloatingText(Vector3 startPos, string content, Color color, float scale)
        {
            GameObject textObj = new GameObject("[Fx_DamageText]");
            textObj.transform.position = startPos + new Vector3(UnityEngine.Random.Range(-0.4f, 0.4f), 0f, UnityEngine.Random.Range(-0.4f, 0.4f));
            TextMesh textMesh = textObj.AddComponent<TextMesh>();
            textMesh.text = content;
            textMesh.fontSize = 44;
            textMesh.characterSize = 0.085f * scale;
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.fontStyle = FontStyle.Bold;
            textMesh.color = color;

            RegisterFx(textObj, 0.85f, null, Vector3.zero, (fx, dt) =>
            {
                fx.FxObject.transform.position += Vector3.up * (1.85f * dt);
                Camera cam = Camera.main;
                if (cam != null)
                {
                    fx.FxObject.transform.rotation = cam.transform.rotation;
                }
                float alpha = 1f - Mathf.Clamp01(fx.ElapsedSeconds / fx.TotalSeconds);
                textMesh.color = new Color(color.r, color.g, color.b, alpha);
            });
        }

        // ==================== 底层通用光环/弧线/粒子构建工具 ====================
        private static void SpawnExpandingRingFx(Vector3 center, float startRadius, float endRadius, Color color, float duration, float lineWidth)
        {
            GameObject obj = new GameObject("[Fx_ExpandingRing]");
            obj.transform.position = center;
            LineRenderer ring = CreateCircleLine(obj.transform, "Ring", 1f, 0f, lineWidth, color);
            ring.transform.localScale = new Vector3(startRadius, 1f, startRadius);

            RegisterFx(obj, duration, null, Vector3.zero, (fx, _) =>
            {
                float progress = Mathf.Clamp01(fx.ElapsedSeconds / fx.TotalSeconds);
                float eased = 1f - (1f - progress) * (1f - progress);
                float currentRadius = Mathf.Lerp(startRadius, endRadius, eased);
                ring.transform.localScale = new Vector3(currentRadius, 1f, currentRadius);
                ring.widthMultiplier = Mathf.Lerp(lineWidth, 0.03f, progress);
                SetLineAlpha(ring, color, (1f - progress) * color.a);
            });
        }

        private static LineRenderer CreateCircleLine(Transform parent, string name, float radius, float localY, float width, Color color)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = new Vector3(0f, localY, 0f);
            LineRenderer line = obj.AddComponent<LineRenderer>();
            line.material = GetLineMaterial();
            line.useWorldSpace = false;
            line.loop = true;
            line.startWidth = width;
            line.endWidth = width;
            line.startColor = color;
            line.endColor = color;

            const int segments = 32;
            line.positionCount = segments;
            for (int index = 0; index < segments; index++)
            {
                float rad = index * Mathf.PI * 2f / segments;
                line.SetPosition(index, new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius));
            }
            return line;
        }

        private static LineRenderer CreateArcLine(
            GameObject host,
            float radius,
            float startAngleDeg,
            float endAngleDeg,
            int segments,
            float startWidth,
            float endWidth,
            Color startColor,
            Color endColor)
        {
            LineRenderer line = host.AddComponent<LineRenderer>();
            line.material = GetLineMaterial();
            line.useWorldSpace = false;
            line.loop = false;
            line.startWidth = startWidth;
            line.endWidth = endWidth;
            line.startColor = startColor;
            line.endColor = endColor;
            line.positionCount = segments + 1;

            for (int index = 0; index <= segments; index++)
            {
                float angleDeg = Mathf.Lerp(startAngleDeg, endAngleDeg, index / (float)segments);
                float rad = angleDeg * Mathf.Deg2Rad;
                line.SetPosition(index, new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius));
            }
            return line;
        }

        private static LineRenderer CreateSegmentLine(GameObject host, Vector3 start, Vector3 end, float startWidth, float endWidth, Color startColor, Color endColor)
        {
            LineRenderer line = host.AddComponent<LineRenderer>();
            line.material = GetLineMaterial();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.SetPosition(0, start);
            line.SetPosition(1, end);
            line.startWidth = startWidth;
            line.endWidth = endWidth;
            line.startColor = startColor;
            line.endColor = endColor;
            return line;
        }

        private static void CreateBurstParticles(
            Transform parent,
            Vector3 localPos,
            Color colorA,
            Color colorB,
            int count,
            float speed,
            float life,
            bool loop,
            float radius)
        {
            GameObject psObj = new GameObject("Particles");
            psObj.transform.SetParent(parent, false);
            psObj.transform.localPosition = localPos;
            ParticleSystem ps = psObj.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = loop;
            main.duration = life;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.55f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.24f);
            main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count * 3;

            ParticleSystem.EmissionModule emission = ps.emission;
            if (loop)
            {
                emission.rateOverTime = count * 1.4f;
            }
            else
            {
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            }

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystemRenderer renderer = psObj.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.material = GetLineMaterial();
            }
            ps.Play();
        }

        private static void StripColliderAndGlow(GameObject obj, Color color)
        {
            Collider col = obj.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            Renderer renderer = obj.GetComponent<Renderer>();
            if (renderer != null && renderer.material != null)
            {
                renderer.material.color = color;
                if (renderer.material.HasProperty("_EmissionColor"))
                {
                    renderer.material.EnableKeyword("_EMISSION");
                    renderer.material.SetColor("_EmissionColor", color * 1.2f);
                }
            }
        }

        private static Material GetLineMaterial()
        {
            if (_sharedLineMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default")
                    ?? Shader.Find("UI/Default")
                    ?? Shader.Find("Unlit/Color")
                    ?? Shader.Find("Standard");
                _sharedLineMaterial = new Material(shader);
            }
            return _sharedLineMaterial;
        }

        private static void SetLineAlpha(LineRenderer line, Color baseColor, float alpha)
        {
            if (line == null) return;
            float clamped = Mathf.Clamp01(alpha);
            line.startColor = new Color(baseColor.r, baseColor.g, baseColor.b, clamped * 0.35f);
            line.endColor = new Color(baseColor.r, baseColor.g, baseColor.b, clamped);
        }

        private static Color ResolveProfessionColor(int profession)
        {
            switch (profession)
            {
                case 2: return new Color(0.32f, 0.85f, 1.0f, 0.95f);
                case 3: return new Color(0.95f, 0.22f, 0.45f, 0.95f);
                case 4: return new Color(0.30f, 0.95f, 0.45f, 0.95f);
                default: return new Color(1.0f, 0.62f, 0.14f, 0.95f);
            }
        }

        private static Vector3 ToVec3(Vector3Proto proto)
        {
            return new Vector3(proto.X, proto.Y, proto.Z);
        }

        private static void RegisterFx(GameObject fxObj, float durationSeconds, Transform followTarget, Vector3 followOffset, Action<ActiveFx, float> onTick)
        {
            ActiveFxList.Add(new ActiveFx
            {
                FxObject = fxObj,
                FollowTarget = followTarget,
                FollowOffset = followOffset,
                ElapsedSeconds = 0f,
                TotalSeconds = Mathf.Max(0.1f, durationSeconds),
                OnTick = onTick
            });
        }
    }
}
