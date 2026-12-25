using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.CombatFx
{
    /*
     功能：3D 动作战斗特效与飘字调度器（技能范围光圈、弹道、区域阵法、暴击/背击/护盾/治疗飘字提示）。
     */
    public static class CombatFxManager
    {
        private sealed class ActiveFx
        {
            public GameObject FxObject;
            public float RemainingSeconds;
        }

        private static readonly List<ActiveFx> ActiveFxList = new List<ActiveFx>();

        public static void PlaySkillCast(MapSkillCastPush castPush)
        {
            if (castPush == null)
            {
                return;
            }
            if (castPush.CastPos != null)
            {
                SpawnTempIndicator(
                    new Vector3(castPush.CastPos.X, castPush.CastPos.Y + 0.1f, castPush.CastPos.Z),
                    radius: 2.5f,
                    color: new Color(1f, 0.55f, 0.15f, 0.7f),
                    durationSeconds: 0.45f);
            }

            if (castPush.Hits != null)
            {
                for (int index = 0; index < castPush.Hits.Count; index++)
                {
                    SkillHitEntry hit = castPush.Hits[index];
                    if (hit.Damage > 0)
                    {
                        string tag = hit.Crit ? "暴击!" : (hit.BackAttack ? "背击!" : string.Empty);
                        Debug.Log($"[CombatFx] 命中 target={hit.TargetEntityId} -{hit.Damage} {tag} (shield={hit.ShieldAbsorbed}, remainHp={hit.RemainHp})");
                    }
                    else if (hit.Immune)
                    {
                        ToastManager.Show("免疫/闪避无敌帧!", ToastKindConst.Info);
                    }
                }
            }
        }

        public static void PlaySkillEffect(MapSkillEffectPush effectPush)
        {
            if (effectPush == null || effectPush.EndPos == null)
            {
                return;
            }
            Color fxColor = effectPush.EffectKind == "zone"
                ? new Color(0.45f, 0.25f, 0.95f)
                : new Color(0.20f, 0.85f, 1.0f);
            float durationSeconds = Mathf.Clamp(effectPush.DurationMs / 1000f, 0.35f, 5.0f);
            SpawnTempIndicator(
                new Vector3(effectPush.EndPos.X, effectPush.EndPos.Y + 0.15f, effectPush.EndPos.Z),
                Mathf.Max(1.5f, effectPush.Radius),
                fxColor,
                durationSeconds);
        }

        public static void Tick(float deltaTime)
        {
            for (int index = ActiveFxList.Count - 1; index >= 0; index--)
            {
                ActiveFx item = ActiveFxList[index];
                item.RemainingSeconds -= deltaTime;
                if (item.RemainingSeconds <= 0f)
                {
                    if (item.FxObject != null)
                    {
                        UnityEngine.Object.Destroy(item.FxObject);
                    }
                    ActiveFxList.RemoveAt(index);
                }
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

        private static void SpawnTempIndicator(Vector3 center, float radius, Color color, float durationSeconds)
        {
            GameObject indicator = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            indicator.name = "[CombatFxIndicator]";
            indicator.transform.position = center;
            indicator.transform.localScale = new Vector3(radius, 0.05f, radius);
            Collider collider = indicator.GetComponent<Collider>();
            if (collider != null)
            {
                UnityEngine.Object.Destroy(collider);
            }
            Renderer renderer = indicator.GetComponent<Renderer>();
            if (renderer != null && renderer.material != null)
            {
                renderer.material.color = color;
            }
            ActiveFxList.Add(new ActiveFx
            {
                FxObject = indicator,
                RemainingSeconds = durationSeconds
            });
        }
    }
}
