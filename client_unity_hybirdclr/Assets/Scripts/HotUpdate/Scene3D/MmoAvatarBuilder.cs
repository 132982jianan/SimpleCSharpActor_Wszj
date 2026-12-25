using UnityEngine;

namespace SimpleRustActor.HotUpdate.Scene3D
{
    /*
     功能：3D Action MMORPG 多部件骨骼风角色/怪物/NPC/掉落物与头顶血条名牌组装器（纯运行时无外部商业素材依赖，彻底告别单一白盒胶囊体）。
     */
    public static class MmoAvatarBuilder
    {
        public sealed class AvatarRig
        {
            public GameObject Root;
            public Transform VisualBody;
            public Transform WeaponPivot;
            public Transform NameplateRoot;
            public Transform HpFillQuad;
            public TextMesh NameText;
            public float AttackAnimTimer;
            public float WalkPhase;
            public float BaseScale = 1f;
        }

        public static AvatarRig CreateHeroAvatar(string name, int profession, bool isSelf, int level, int hp, int maxHp)
        {
            GameObject root = new GameObject($"Hero_{name}");
            Transform body = new GameObject("VisualBody").transform;
            body.SetParent(root.transform, false);

            // 脚下光环（主角为金色光圈，其他玩家为青色光圈）
            Color ringColor = isSelf ? new Color(1.0f, 0.80f, 0.22f, 0.9f) : new Color(0.25f, 0.85f, 1.0f, 0.85f);
            CreatePart(root.transform, "FootRing", PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f), new Vector3(1.45f, 0.02f, 1.45f), Vector3.zero, ringColor, metallic: 0.4f);

            // 按 4 职业配色与专属装备外观
            Color armorColor;
            Color accentColor;
            Color capeColor;
            switch (profession)
            {
                case 2: // 法师
                    armorColor = new Color(0.20f, 0.34f, 0.78f);
                    accentColor = new Color(0.35f, 0.88f, 1.0f);
                    capeColor = new Color(0.14f, 0.20f, 0.52f);
                    break;
                case 3: // 刺客
                    armorColor = new Color(0.18f, 0.16f, 0.24f);
                    accentColor = new Color(0.95f, 0.22f, 0.35f);
                    capeColor = new Color(0.32f, 0.10f, 0.18f);
                    break;
                case 4: // 弓手
                    armorColor = new Color(0.18f, 0.48f, 0.30f);
                    accentColor = new Color(0.88f, 0.75f, 0.28f);
                    capeColor = new Color(0.12f, 0.32f, 0.18f);
                    break;
                default: // 战士
                    armorColor = new Color(0.58f, 0.62f, 0.70f);
                    accentColor = new Color(0.95f, 0.72f, 0.18f);
                    capeColor = new Color(0.76f, 0.14f, 0.16f);
                    break;
            }

            // 双腿 + 战靴
            CreatePart(body, "LeftLeg", PrimitiveType.Capsule, new Vector3(-0.20f, 0.45f, 0f), new Vector3(0.26f, 0.45f, 0.26f), Vector3.zero, armorColor * 0.75f);
            CreatePart(body, "RightLeg", PrimitiveType.Capsule, new Vector3(0.20f, 0.45f, 0f), new Vector3(0.26f, 0.45f, 0.26f), Vector3.zero, armorColor * 0.75f);

            // 胸甲躯干 + 腰带 + 披风
            CreatePart(body, "Torso", PrimitiveType.Cube, new Vector3(0f, 1.18f, 0f), new Vector3(0.72f, 0.82f, 0.44f), Vector3.zero, armorColor, metallic: 0.5f);
            CreatePart(body, "Belt", PrimitiveType.Cube, new Vector3(0f, 0.84f, 0f), new Vector3(0.76f, 0.14f, 0.48f), Vector3.zero, accentColor, metallic: 0.7f);
            CreatePart(body, "Cape", PrimitiveType.Cube, new Vector3(0f, 1.02f, -0.28f), new Vector3(0.66f, 1.05f, 0.08f), new Vector3(12f, 0f, 0f), capeColor);

            // 左右肩甲
            CreatePart(body, "ShoulderL", PrimitiveType.Sphere, new Vector3(-0.48f, 1.48f, 0f), new Vector3(0.36f, 0.30f, 0.36f), Vector3.zero, accentColor, metallic: 0.65f);
            CreatePart(body, "ShoulderR", PrimitiveType.Sphere, new Vector3(0.48f, 1.48f, 0f), new Vector3(0.36f, 0.30f, 0.36f), Vector3.zero, accentColor, metallic: 0.65f);

            // 头部 + 职业头饰
            CreatePart(body, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.84f, 0f), new Vector3(0.44f, 0.46f, 0.44f), Vector3.zero, new Color(0.95f, 0.82f, 0.72f));
            if (profession == 1)
            {
                // 战士黄金头盔与羽冠
                CreatePart(body, "Helm", PrimitiveType.Sphere, new Vector3(0f, 1.92f, -0.02f), new Vector3(0.48f, 0.36f, 0.48f), Vector3.zero, armorColor, metallic: 0.7f);
                CreatePart(body, "Crest", PrimitiveType.Cube, new Vector3(0f, 2.15f, -0.04f), new Vector3(0.08f, 0.24f, 0.42f), Vector3.zero, capeColor);
            }
            else if (profession == 2)
            {
                // 法师奥术尖帽与光环
                CreatePart(body, "HatBrim", PrimitiveType.Cylinder, new Vector3(0f, 2.02f, 0f), new Vector3(0.75f, 0.04f, 0.75f), Vector3.zero, armorColor);
                CreatePart(body, "HatCone", PrimitiveType.Cylinder, new Vector3(0f, 2.24f, -0.04f), new Vector3(0.32f, 0.24f, 0.32f), new Vector3(-12f, 0f, 0f), accentColor);
            }
            else
            {
                // 刺客/弓手兜帽
                CreatePart(body, "Hood", PrimitiveType.Sphere, new Vector3(0f, 1.90f, -0.04f), new Vector3(0.50f, 0.48f, 0.50f), Vector3.zero, capeColor);
            }

            // 武器挂点（右手）
            Transform weaponPivot = new GameObject("WeaponPivot").transform;
            weaponPivot.SetParent(body, false);
            weaponPivot.localPosition = new Vector3(0.52f, 1.25f, 0.15f);

            if (profession == 1)
            {
                // 圣光巨剑 + 左手盾牌
                CreatePart(weaponPivot, "SwordHandle", PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.15f), new Vector3(0.08f, 0.22f, 0.08f), new Vector3(70f, 0f, 0f), new Color(0.35f, 0.22f, 0.12f));
                CreatePart(weaponPivot, "SwordGuard", PrimitiveType.Cube, new Vector3(0f, 0.10f, 0.35f), new Vector3(0.42f, 0.08f, 0.10f), Vector3.zero, accentColor, metallic: 0.8f);
                CreatePart(weaponPivot, "SwordBlade", PrimitiveType.Cube, new Vector3(0f, 0.28f, 1.05f), new Vector3(0.16f, 0.06f, 1.35f), new Vector3(-12f, 0f, 0f), new Color(1.0f, 0.84f, 0.32f), emissive: true);
                CreatePart(body, "Shield", PrimitiveType.Cylinder, new Vector3(-0.56f, 1.18f, 0.25f), new Vector3(0.68f, 0.08f, 0.68f), new Vector3(90f, 0f, 0f), accentColor, metallic: 0.7f);
            }
            else if (profession == 2)
            {
                // 奥术法杖 + 悬浮魔晶球
                CreatePart(weaponPivot, "StaffPole", PrimitiveType.Cylinder, new Vector3(0f, 0.20f, 0.30f), new Vector3(0.08f, 1.15f, 0.08f), new Vector3(12f, 0f, 0f), new Color(0.45f, 0.30f, 0.16f));
                CreatePart(weaponPivot, "StaffOrb", PrimitiveType.Sphere, new Vector3(0f, 1.38f, 0.54f), new Vector3(0.32f, 0.32f, 0.32f), Vector3.zero, accentColor, emissive: true);
            }
            else if (profession == 3)
            {
                // 影舞双刃
                CreatePart(weaponPivot, "DaggerR", PrimitiveType.Cube, new Vector3(0f, 0f, 0.55f), new Vector3(0.08f, 0.05f, 0.85f), Vector3.zero, accentColor, emissive: true);
                CreatePart(body, "DaggerL", PrimitiveType.Cube, new Vector3(-0.52f, 1.18f, 0.55f), new Vector3(0.08f, 0.05f, 0.85f), Vector3.zero, accentColor, emissive: true);
            }
            else
            {
                // 疾风长弓 + 箭袋
                CreatePart(weaponPivot, "BowUpper", PrimitiveType.Cube, new Vector3(0f, 0.36f, 0.35f), new Vector3(0.08f, 0.72f, 0.10f), new Vector3(24f, 0f, 0f), accentColor);
                CreatePart(weaponPivot, "BowLower", PrimitiveType.Cube, new Vector3(0f, -0.36f, 0.35f), new Vector3(0.08f, 0.72f, 0.10f), new Vector3(-24f, 0f, 0f), accentColor);
                CreatePart(body, "Quiver", PrimitiveType.Cylinder, new Vector3(-0.20f, 1.28f, -0.34f), new Vector3(0.22f, 0.45f, 0.22f), new Vector3(0f, 0f, 20f), new Color(0.48f, 0.30f, 0.14f));
            }

            AvatarRig rig = new AvatarRig
            {
                Root = root,
                VisualBody = body,
                WeaponPivot = weaponPivot,
                BaseScale = 1f
            };
            AttachNameplate(rig, $"Lv.{level} {name}", isSelf ? new Color(0.40f, 0.96f, 0.58f) : new Color(0.45f, 0.85f, 1f), 2.75f, hp, maxHp);
            return rig;
        }

        public static AvatarRig CreateMonsterAvatar(string name, int configId, int level, int hp, int maxHp)
        {
            bool isBoss = configId >= 2000;
            float scale = isBoss ? 1.85f : 1.05f;
            Color bodyColor = isBoss ? new Color(0.48f, 0.08f, 0.14f) : new Color(0.55f, 0.24f, 0.18f);
            Color eyeColor = new Color(1.0f, 0.22f, 0.12f);

            GameObject root = new GameObject($"Monster_{name}");
            Transform body = new GameObject("VisualBody").transform;
            body.SetParent(root.transform, false);
            body.localScale = Vector3.one * scale;

            CreatePart(root.transform, "ThreatRing", PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f), new Vector3(1.5f * scale, 0.02f, 1.5f * scale), Vector3.zero, new Color(0.95f, 0.18f, 0.16f));
            CreatePart(body, "Torso", PrimitiveType.Cube, new Vector3(0f, 1.05f, 0f), new Vector3(0.95f, 0.95f, 0.72f), Vector3.zero, bodyColor);
            CreatePart(body, "Head", PrimitiveType.Cube, new Vector3(0f, 1.72f, 0.18f), new Vector3(0.56f, 0.52f, 0.56f), Vector3.zero, bodyColor * 0.85f);
            CreatePart(body, "EyeL", PrimitiveType.Sphere, new Vector3(-0.14f, 1.78f, 0.46f), new Vector3(0.11f, 0.11f, 0.11f), Vector3.zero, eyeColor, emissive: true);
            CreatePart(body, "EyeR", PrimitiveType.Sphere, new Vector3(0.14f, 1.78f, 0.46f), new Vector3(0.11f, 0.11f, 0.11f), Vector3.zero, eyeColor, emissive: true);
            CreatePart(body, "HornL", PrimitiveType.Cylinder, new Vector3(-0.28f, 2.12f, 0.12f), new Vector3(0.12f, 0.28f, 0.12f), new Vector3(12f, 0f, 26f), new Color(0.88f, 0.80f, 0.62f));
            CreatePart(body, "HornR", PrimitiveType.Cylinder, new Vector3(0.28f, 2.12f, 0.12f), new Vector3(0.12f, 0.28f, 0.12f), new Vector3(12f, 0f, -26f), new Color(0.88f, 0.80f, 0.62f));
            CreatePart(body, "LegL", PrimitiveType.Cube, new Vector3(-0.28f, 0.35f, 0f), new Vector3(0.30f, 0.70f, 0.32f), Vector3.zero, bodyColor * 0.7f);
            CreatePart(body, "LegR", PrimitiveType.Cube, new Vector3(0.28f, 0.35f, 0f), new Vector3(0.30f, 0.70f, 0.32f), Vector3.zero, bodyColor * 0.7f);

            Transform weaponPivot = new GameObject("WeaponPivot").transform;
            weaponPivot.SetParent(body, false);
            weaponPivot.localPosition = new Vector3(0.62f, 1.10f, 0.25f);
            CreatePart(weaponPivot, "Club", PrimitiveType.Cylinder, new Vector3(0f, 0.20f, 0.45f), new Vector3(0.18f, 0.75f, 0.18f), new Vector3(68f, 0f, 0f), new Color(0.35f, 0.32f, 0.38f));

            AvatarRig rig = new AvatarRig
            {
                Root = root,
                VisualBody = body,
                WeaponPivot = weaponPivot,
                BaseScale = scale
            };
            AttachNameplate(rig, isBoss ? $"[BOSS] Lv.{level} {name}" : $"Lv.{level} {name}", isBoss ? new Color(1f, 0.62f, 0.15f) : new Color(1f, 0.35f, 0.32f), 2.55f * scale, hp, maxHp);
            return rig;
        }

        public static AvatarRig CreateNpcAvatar(string name)
        {
            GameObject root = new GameObject($"Npc_{name}");
            Transform body = new GameObject("VisualBody").transform;
            body.SetParent(root.transform, false);

            CreatePart(root.transform, "NpcRing", PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f), new Vector3(1.55f, 0.02f, 1.55f), Vector3.zero, new Color(1f, 0.84f, 0.20f));
            CreatePart(body, "Robe", PrimitiveType.Cylinder, new Vector3(0f, 0.90f, 0f), new Vector3(0.75f, 0.90f, 0.75f), Vector3.zero, new Color(0.92f, 0.74f, 0.22f));
            CreatePart(body, "Head", PrimitiveType.Sphere, new Vector3(0f, 2.02f, 0f), new Vector3(0.46f, 0.46f, 0.46f), Vector3.zero, new Color(0.96f, 0.84f, 0.72f));
            CreatePart(body, "QuestMarkBar", PrimitiveType.Cube, new Vector3(0f, 2.95f, 0f), new Vector3(0.14f, 0.46f, 0.14f), Vector3.zero, new Color(1f, 0.88f, 0.10f), emissive: true);
            CreatePart(body, "QuestMarkDot", PrimitiveType.Sphere, new Vector3(0f, 2.55f, 0f), new Vector3(0.16f, 0.16f, 0.16f), Vector3.zero, new Color(1f, 0.88f, 0.10f), emissive: true);

            AvatarRig rig = new AvatarRig
            {
                Root = root,
                VisualBody = body,
                BaseScale = 1f
            };
            AttachNameplate(rig, $"[NPC] {name}", new Color(1f, 0.92f, 0.35f), 3.45f, 1, 1, showHpBar: false);
            return rig;
        }

        public static AvatarRig CreateDropAvatar(string name)
        {
            GameObject root = new GameObject($"Drop_{name}");
            Transform body = new GameObject("VisualBody").transform;
            body.SetParent(root.transform, false);

            CreatePart(body, "Chest", PrimitiveType.Cube, new Vector3(0f, 0.32f, 0f), new Vector3(0.55f, 0.42f, 0.42f), Vector3.zero, new Color(0.96f, 0.72f, 0.18f), emissive: true);
            CreatePart(body, "LightBeam", PrimitiveType.Cylinder, new Vector3(0f, 1.80f, 0f), new Vector3(0.22f, 1.80f, 0.22f), Vector3.zero, new Color(0.35f, 1.0f, 0.55f), emissive: true);

            AvatarRig rig = new AvatarRig
            {
                Root = root,
                VisualBody = body,
                BaseScale = 1f
            };
            AttachNameplate(rig, name, new Color(0.45f, 1f, 0.62f), 1.45f, 1, 1, showHpBar: false);
            return rig;
        }

        public static void UpdateHpBar(AvatarRig rig, int hp, int maxHp)
        {
            if (rig == null || rig.HpFillQuad == null) return;
            float ratio = maxHp > 0 ? Mathf.Clamp01((float)hp / maxHp) : 0f;
            rig.HpFillQuad.localScale = new Vector3(Mathf.Max(0.001f, 1.36f * ratio), 0.13f, 1f);
            rig.HpFillQuad.localPosition = new Vector3(-0.68f * (1f - ratio), 0f, -0.01f);
        }

        public static void TickRigAnimation(AvatarRig rig, float deltaTime, bool isMoving, Camera mainCamera)
        {
            if (rig == null || rig.Root == null) return;

            if (rig.VisualBody != null)
            {
                if (isMoving)
                {
                    rig.WalkPhase += deltaTime * 11f;
                    rig.VisualBody.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(rig.WalkPhase)) * 0.16f, 0f);
                }
                else
                {
                    rig.WalkPhase += deltaTime * 2.2f;
                    rig.VisualBody.localPosition = new Vector3(0f, Mathf.Sin(rig.WalkPhase) * 0.04f, 0f);
                }
            }

            if (rig.WeaponPivot != null)
            {
                if (rig.AttackAnimTimer > 0f)
                {
                    rig.AttackAnimTimer = Mathf.Max(0f, rig.AttackAnimTimer - deltaTime);
                    float swingAngle = Mathf.Sin((rig.AttackAnimTimer / 0.35f) * Mathf.PI) * 95f;
                    rig.WeaponPivot.localRotation = Quaternion.Euler(swingAngle, -swingAngle * 0.4f, 0f);
                }
                else
                {
                    rig.WeaponPivot.localRotation = Quaternion.identity;
                }
            }

            if (rig.NameplateRoot != null && mainCamera != null)
            {
                rig.NameplateRoot.rotation = mainCamera.transform.rotation;
            }
        }

        private static void AttachNameplate(AvatarRig rig, string title, Color nameColor, float height, int hp, int maxHp, bool showHpBar = true)
        {
            GameObject plate = new GameObject("Nameplate");
            plate.transform.SetParent(rig.Root.transform, false);
            plate.transform.localPosition = new Vector3(0f, height, 0f);
            rig.NameplateRoot = plate.transform;

            GameObject textObj = new GameObject("NameText");
            textObj.transform.SetParent(plate.transform, false);
            textObj.transform.localPosition = new Vector3(0f, 0.24f, 0f);
            TextMesh tm = textObj.AddComponent<TextMesh>();
            tm.text = title;
            tm.fontSize = 36;
            tm.characterSize = 0.08f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = nameColor;
            rig.NameText = tm;

            if (showHpBar)
            {
                GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
                bg.name = "HpBg";
                bg.transform.SetParent(plate.transform, false);
                bg.transform.localScale = new Vector3(1.42f, 0.18f, 1f);
                StripColliderAndTint(bg, new Color(0.08f, 0.08f, 0.10f), emissive: false);

                GameObject fill = GameObject.CreatePrimitive(PrimitiveType.Quad);
                fill.name = "HpFill";
                fill.transform.SetParent(plate.transform, false);
                StripColliderAndTint(fill, nameColor, emissive: true);
                rig.HpFillQuad = fill.transform;
                UpdateHpBar(rig, hp, maxHp);
            }
        }

        private static void CreatePart(
            Transform parent,
            string partName,
            PrimitiveType primitive,
            Vector3 localPos,
            Vector3 localScale,
            Vector3 localEuler,
            Color color,
            float metallic = 0.15f,
            bool emissive = false)
        {
            GameObject obj = GameObject.CreatePrimitive(primitive);
            obj.name = partName;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = localPos;
            obj.transform.localScale = localScale;
            obj.transform.localEulerAngles = localEuler;
            StripColliderAndTint(obj, color, emissive, metallic);
        }

        private static void StripColliderAndTint(GameObject obj, Color color, bool emissive, float metallic = 0.15f)
        {
            Collider col = obj.GetComponent<Collider>();
            if (col != null)
            {
                Object.Destroy(col);
            }
            Renderer renderer = obj.GetComponent<Renderer>();
            if (renderer != null && renderer.material != null)
            {
                renderer.material.color = color;
                if (renderer.material.HasProperty("_Metallic"))
                {
                    renderer.material.SetFloat("_Metallic", metallic);
                }
                if (emissive && renderer.material.HasProperty("_EmissionColor"))
                {
                    renderer.material.EnableKeyword("_EMISSION");
                    renderer.material.SetColor("_EmissionColor", color * 0.75f);
                }
            }
        }
    }
}
