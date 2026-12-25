#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace SimpleRustActor.Editor.Map
{
    /*
     功能：Unity 编辑器离线地图碰撞网格烘焙工具，采样当前场景 NavMesh/Collider 阻挡并导出
          server/Common/Cfg/Maps/map_{mapId}.mapgrid.json 供纯 C# 服务端 MapCollisionGrid 直接读取。
     */
    public static class MapCollisionBaker
    {
        [MenuItem("Tools/MMO/Bake Current Scene Collision Grid (map_101)")]
        public static void BakeDefaultMap101()
        {
            BakeMapCollision(mapId: 101, width: 120, height: 120, cellSize: 1.0f);
        }

        public static void BakeMapCollision(int mapId, int width, int height, float cellSize)
        {
            int cols = Mathf.CeilToInt(width / cellSize);
            int rows = Mathf.CeilToInt(height / cellSize);
            StringBuilder blockedBuilder = new StringBuilder();
            bool hasAny = false;

            for (int row = 0; row < rows; row++)
            {
                for (int col = 0; col < cols; col++)
                {
                    Vector3 samplePoint = new Vector3((col + 0.5f) * cellSize, 0.5f, (row + 0.5f) * cellSize);
                    bool walkable = NavMesh.SamplePosition(samplePoint, out NavMeshHit _, cellSize * 0.6f, NavMesh.AllAreas);
                    if (!walkable)
                    {
                        if (hasAny)
                        {
                            blockedBuilder.Append(',');
                        }
                        blockedBuilder.Append(row * cols + col);
                        hasAny = true;
                    }
                }
            }

            string outputDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../server/Common/Cfg/Maps"));
            Directory.CreateDirectory(outputDir);
            string outputPath = Path.Combine(outputDir, $"map_{mapId}.mapgrid.json");
            string jsonContent = $"{{\"mapId\":{mapId},\"width\":{width},\"height\":{height},\"cellSize\":{cellSize},\"blockedCells\":[{blockedBuilder}]}}";
            File.WriteAllText(outputPath, jsonContent, new UTF8Encoding(false));
            Debug.Log($"[MapCollisionBaker] 已烘焙导出碰撞网格: {outputPath} ({cols}x{rows})");
        }
    }
}
#endif
