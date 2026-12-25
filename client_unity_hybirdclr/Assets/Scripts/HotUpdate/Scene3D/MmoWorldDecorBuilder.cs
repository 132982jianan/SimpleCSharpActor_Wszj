using System.Collections.Generic;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.Scene3D
{
    /*
     功能：3D 奇幻 MMO 场景环境构建器（程序化高清纹理地面、晨曦主城圣殿广场/水晶喷泉/火炬石柱/城门/双传送阵、野外森林遗迹、跨服龙脊熔岩与选角 3D 展示台）。
     */
    public static class MmoWorldDecorBuilder
    {
        public sealed class PortalTrigger
        {
            public Vector3 Position;
            public int TargetMapId;
            public string Label;
            public Transform SpinRing;
        }

        public static void SetupFantasyLighting(bool isCross, bool isSafeZone)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = isCross
                    ? new Color(0.11f, 0.06f, 0.18f)
                    : (isSafeZone ? new Color(0.16f, 0.28f, 0.44f) : new Color(0.18f, 0.30f, 0.26f));
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.010f;
            RenderSettings.fogColor = isCross
                ? new Color(0.14f, 0.08f, 0.22f)
                : (isSafeZone ? new Color(0.20f, 0.32f, 0.46f) : new Color(0.18f, 0.28f, 0.24f));
            RenderSettings.ambientLight = isCross
                ? new Color(0.55f, 0.44f, 0.68f)
                : new Color(0.68f, 0.72f, 0.78f);

            Light existingLight = Object.FindObjectOfType<Light>();
            if (existingLight == null)
            {
                GameObject lightObj = new GameObject("[MmoSunLight]");
                Light sunLight = lightObj.AddComponent<Light>();
                sunLight.type = LightType.Directional;
                sunLight.intensity = 1.25f;
                sunLight.color = isCross ? new Color(0.85f, 0.72f, 1.0f) : new Color(1.0f, 0.96f, 0.88f);
                lightObj.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                Object.DontDestroyOnLoad(lightObj);
            }
            else
            {
                existingLight.intensity = 1.25f;
            }
        }

        public static List<PortalTrigger> BuildEnvironment(Transform sceneRoot, int mapId, float width, float depth, bool isCross, bool isSafeZone, out Transform rotatingCenterpiece)
        {
            rotatingCenterpiece = null;
            List<PortalTrigger> portals = new List<PortalTrigger>();
            SetupFantasyLighting(isCross, isSafeZone);

            // 1. 程序化高清棋盘石板/草地/熔岩材质地面（保留 MeshCollider 支持鼠标点击地面寻路）
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "MmoTerrainGround";
            ground.transform.SetParent(sceneRoot, false);
            ground.transform.position = new Vector3(width * 0.5f, 0f, depth * 0.5f);
            ground.transform.localScale = new Vector3(width / 10f, 1f, depth / 10f);
            Renderer groundRenderer = ground.GetComponent<Renderer>();
            if (groundRenderer != null && groundRenderer.material != null)
            {
                Texture2D tileTex = CreateProceduralGroundTexture(isCross, isSafeZone);
                groundRenderer.material.mainTexture = tileTex;
                groundRenderer.material.mainTextureScale = new Vector2(width / 4f, depth / 4f);
                groundRenderer.material.color = Color.white;
            }

            Vector3 center = new Vector3(width * 0.5f, 0f, depth * 0.5f);

            if (mapId == 101)
            {
                // === 晨曦主城：中央圣光广场 + 悬浮水晶尖塔 + 8 根火炬大理石柱 + 城墙 + 松树 + 双传送阵 ===
                BuildDecorPart(sceneRoot, "PlazaOuter", PrimitiveType.Cylinder, center + new Vector3(0f, 0.04f, 0f), new Vector3(26f, 0.05f, 26f), new Color(0.58f, 0.56f, 0.52f));
                BuildDecorPart(sceneRoot, "PlazaInner", PrimitiveType.Cylinder, center + new Vector3(0f, 0.07f, 0f), new Vector3(14f, 0.05f, 14f), new Color(0.76f, 0.68f, 0.44f));
                BuildDecorPart(sceneRoot, "FountainBase", PrimitiveType.Cylinder, center + new Vector3(0f, 0.55f, 0f), new Vector3(4.2f, 0.55f, 4.2f), new Color(0.72f, 0.74f, 0.78f));
                BuildDecorPart(sceneRoot, "FountainWater", PrimitiveType.Cylinder, center + new Vector3(0f, 0.95f, 0f), new Vector3(3.6f, 0.15f, 3.6f), new Color(0.22f, 0.72f, 0.98f), emissive: true);

                GameObject crystal = BuildDecorPart(sceneRoot, "SacredCrystal", PrimitiveType.Cube, center + new Vector3(0f, 3.2f, 0f), new Vector3(1.1f, 2.2f, 1.1f), new Color(0.35f, 0.88f, 1.0f), emissive: true);
                crystal.transform.localEulerAngles = new Vector3(35f, 45f, 35f);
                rotatingCenterpiece = crystal.transform;

                // 8 根主城石柱与火焰盆
                for (int index = 0; index < 8; index++)
                {
                    float angle = index * (Mathf.PI * 2f / 8f);
                    Vector3 pillarPos = center + new Vector3(Mathf.Cos(angle) * 13.5f, 0f, Mathf.Sin(angle) * 13.5f);
                    BuildDecorPart(sceneRoot, $"Pillar_{index}", PrimitiveType.Cylinder, pillarPos + Vector3.up * 2.6f, new Vector3(1.1f, 2.6f, 1.1f), new Color(0.74f, 0.72f, 0.66f));
                    BuildDecorPart(sceneRoot, $"Brazier_{index}", PrimitiveType.Sphere, pillarPos + Vector3.up * 5.4f, new Vector3(0.95f, 0.95f, 0.95f), new Color(1.0f, 0.55f, 0.12f), emissive: true);
                }

                // 主城四向城门与林荫松树
                BuildArchway(sceneRoot, center + new Vector3(0f, 0f, 22f), 0f, new Color(0.62f, 0.60f, 0.56f));
                BuildArchway(sceneRoot, center + new Vector3(0f, 0f, -22f), 0f, new Color(0.62f, 0.60f, 0.56f));
                for (int treeIndex = 0; treeIndex < 16; treeIndex++)
                {
                    float angle = treeIndex * (Mathf.PI * 2f / 16f) + 0.2f;
                    Vector3 treePos = center + new Vector3(Mathf.Cos(angle) * 24f, 0f, Mathf.Sin(angle) * 24f);
                    BuildStylizedTree(sceneRoot, treePos, new Color(0.16f, 0.50f, 0.24f));
                }

                // 主城传送门：左去 102 翡翠原野，右去 201 跨服龙脊荒原
                portals.Add(BuildPortalGate(sceneRoot, center + new Vector3(-9f, 0f, 8f), 102, "传送门 → 102 翡翠原野", new Color(0.18f, 0.85f, 0.45f)));
                portals.Add(BuildPortalGate(sceneRoot, center + new Vector3(9f, 0f, 8f), 201, "跨服裂隙 → 201 龙脊荒原", new Color(0.68f, 0.28f, 1.0f)));
            }
            else if (isCross)
            {
                // === 跨服龙脊荒原 / 跨服竞技场：黑曜石巨柱 + 紫色晶簇 + 回城裂隙 ===
                BuildDecorPart(sceneRoot, "CrossArenaCircle", PrimitiveType.Cylinder, center + new Vector3(0f, 0.04f, 0f), new Vector3(24f, 0.05f, 24f), new Color(0.22f, 0.16f, 0.30f));
                for (int index = 0; index < 10; index++)
                {
                    float angle = index * (Mathf.PI * 2f / 10f);
                    Vector3 pos = center + new Vector3(Mathf.Cos(angle) * 18f, 0f, Mathf.Sin(angle) * 18f);
                    BuildDecorPart(sceneRoot, $"ObsidianSpire_{index}", PrimitiveType.Cube, pos + Vector3.up * 3.2f, new Vector3(1.8f, 6.4f, 1.8f), new Color(0.18f, 0.12f, 0.26f));
                    BuildDecorPart(sceneRoot, $"VoidCrystal_{index}", PrimitiveType.Sphere, pos + Vector3.up * 6.8f, new Vector3(1.1f, 1.1f, 1.1f), new Color(0.75f, 0.25f, 1.0f), emissive: true);
                }
                portals.Add(BuildPortalGate(sceneRoot, new Vector3(20f, 0f, 20f), 101, "返回本服 → 101 晨曦主城", new Color(0.25f, 0.75f, 1.0f)));
            }
            else
            {
                // === 翡翠原野 / 副本：松树、巨岩、废墟石拱与回城传送阵 ===
                for (int index = 0; index < 22; index++)
                {
                    float angle = index * 1.15f;
                    float radius = 14f + (index % 5) * 8f;
                    Vector3 pos = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    if (index % 3 == 0)
                    {
                        BuildDecorPart(sceneRoot, $"Rock_{index}", PrimitiveType.Sphere, pos + Vector3.up * 0.9f, new Vector3(2.8f, 1.9f, 2.4f), new Color(0.45f, 0.44f, 0.42f));
                    }
                    else
                    {
                        BuildStylizedTree(sceneRoot, pos, new Color(0.18f, 0.56f, 0.26f));
                    }
                }
                portals.Add(BuildPortalGate(sceneRoot, new Vector3(16f, 0f, 20f), 101, "返回主城 → 101 晨曦主城", new Color(0.25f, 0.78f, 1.0f)));
            }

            return portals;
        }

        private static PortalTrigger BuildPortalGate(Transform parent, Vector3 pos, int targetMapId, string label, Color glowColor)
        {
            GameObject gateRoot = new GameObject($"Portal_{targetMapId}");
            gateRoot.transform.SetParent(parent, false);
            gateRoot.transform.position = pos;

            BuildDecorPart(gateRoot.transform, "Pad", PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0f), new Vector3(3.4f, 0.08f, 3.4f), new Color(0.25f, 0.28f, 0.34f));
            BuildDecorPart(gateRoot.transform, "LeftPost", PrimitiveType.Cube, new Vector3(-1.6f, 1.8f, 0f), new Vector3(0.45f, 3.6f, 0.45f), new Color(0.42f, 0.44f, 0.50f));
            BuildDecorPart(gateRoot.transform, "RightPost", PrimitiveType.Cube, new Vector3(1.6f, 1.8f, 0f), new Vector3(0.45f, 3.6f, 0.45f), new Color(0.42f, 0.44f, 0.50f));
            BuildDecorPart(gateRoot.transform, "TopBeam", PrimitiveType.Cube, new Vector3(0f, 3.7f, 0f), new Vector3(3.8f, 0.45f, 0.55f), new Color(0.42f, 0.44f, 0.50f));
            GameObject vortex = BuildDecorPart(gateRoot.transform, "Vortex", PrimitiveType.Cylinder, new Vector3(0f, 1.8f, 0f), new Vector3(2.4f, 0.08f, 2.4f), glowColor, emissive: true);
            vortex.transform.localEulerAngles = new Vector3(90f, 0f, 0f);

            GameObject textObj = new GameObject("PortalLabel");
            textObj.transform.SetParent(gateRoot.transform, false);
            textObj.transform.localPosition = new Vector3(0f, 4.45f, 0f);
            TextMesh tm = textObj.AddComponent<TextMesh>();
            tm.text = label;
            tm.fontSize = 36;
            tm.characterSize = 0.09f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = glowColor;

            return new PortalTrigger
            {
                Position = pos,
                TargetMapId = targetMapId,
                Label = label,
                SpinRing = vortex.transform
            };
        }

        private static void BuildArchway(Transform parent, Vector3 pos, float yaw, Color stoneColor)
        {
            GameObject arch = new GameObject("CityArch");
            arch.transform.SetParent(parent, false);
            arch.transform.position = pos;
            arch.transform.localEulerAngles = new Vector3(0f, yaw, 0f);

            BuildDecorPart(arch.transform, "LeftTower", PrimitiveType.Cube, new Vector3(-5.2f, 3.5f, 0f), new Vector3(2.6f, 7.0f, 2.6f), stoneColor);
            BuildDecorPart(arch.transform, "RightTower", PrimitiveType.Cube, new Vector3(5.2f, 3.5f, 0f), new Vector3(2.6f, 7.0f, 2.6f), stoneColor);
            BuildDecorPart(arch.transform, "Bridge", PrimitiveType.Cube, new Vector3(0f, 6.2f, 0f), new Vector3(13.0f, 1.8f, 2.4f), stoneColor * 0.9f);
        }

        private static void BuildStylizedTree(Transform parent, Vector3 pos, Color leafColor)
        {
            GameObject tree = new GameObject("StylizedTree");
            tree.transform.SetParent(parent, false);
            tree.transform.position = pos;

            BuildDecorPart(tree.transform, "Trunk", PrimitiveType.Cylinder, new Vector3(0f, 1.2f, 0f), new Vector3(0.55f, 1.2f, 0.55f), new Color(0.42f, 0.27f, 0.14f));
            BuildDecorPart(tree.transform, "Crown1", PrimitiveType.Sphere, new Vector3(0f, 3.0f, 0f), new Vector3(2.6f, 2.1f, 2.6f), leafColor);
            BuildDecorPart(tree.transform, "Crown2", PrimitiveType.Sphere, new Vector3(0f, 4.3f, 0f), new Vector3(1.8f, 1.6f, 1.8f), leafColor * 1.15f);
        }

        private static GameObject BuildDecorPart(Transform parent, string name, PrimitiveType primitive, Vector3 localPos, Vector3 localScale, Color color, bool emissive = false)
        {
            GameObject obj = GameObject.CreatePrimitive(primitive);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = localPos;
            obj.transform.localScale = localScale;
            Collider col = obj.GetComponent<Collider>();
            if (col != null)
            {
                Object.Destroy(col);
            }
            Renderer renderer = obj.GetComponent<Renderer>();
            if (renderer != null && renderer.material != null)
            {
                renderer.material.color = color;
                if (emissive && renderer.material.HasProperty("_EmissionColor"))
                {
                    renderer.material.EnableKeyword("_EMISSION");
                    renderer.material.SetColor("_EmissionColor", color * 0.8f);
                }
            }
            return obj;
        }

        private static Texture2D CreateProceduralGroundTexture(bool isCross, bool isSafeZone)
        {
            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;

            Color baseCol = isCross
                ? new Color(0.16f, 0.12f, 0.22f)
                : (isSafeZone ? new Color(0.38f, 0.40f, 0.44f) : new Color(0.24f, 0.40f, 0.23f));
            Color accentCol = isCross
                ? new Color(0.32f, 0.14f, 0.45f)
                : (isSafeZone ? new Color(0.30f, 0.32f, 0.36f) : new Color(0.20f, 0.34f, 0.19f));

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = isSafeZone
                        ? (x % 32 < 2 || y % 32 < 2)
                        : (((x / 16 + y / 16) % 2 == 0) && ((x + y) % 7 == 0));
                    float noise = (((x * 37 + y * 91) % 19) - 9) * 0.004f;
                    Color pixel = (border ? accentCol : baseCol) + new Color(noise, noise, noise, 0f);
                    pixel.a = 1f;
                    texture.SetPixel(x, y, pixel);
                }
            }
            texture.Apply();
            return texture;
        }
    }
}
