#if UNITY_EDITOR
using System.IO;
using SimpleRustActor.AOT;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace SimpleRustActor.Editor.UI
{
    /*
     功能：一键生成 3D Action MMORPG 的 Boot.unity 与全部 15 个可编辑 Resources UI Prefab。
     */
    public static class UIPrefabBuilder
    {
        private const string ResourcesDir = "Assets/Resources";
        private const string ScenesDir = "Assets/Scenes";
        private const string BootSceneName = "Boot.unity";

        [MenuItem("Tools/MMO/Build Boot Scene & UI Prefabs")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(ResourcesDir);
            Directory.CreateDirectory(ScenesDir);

            string[] windows =
            {
                UIWindowConst.LoginUI,
                UIWindowConst.RoleSelectUI,
                UIWindowConst.WorldHudUI,
                UIWindowConst.BagEquipModalUI,
                UIWindowConst.GrowthModalUI,
                UIWindowConst.QuestModalUI,
                UIWindowConst.DungeonPvpModalUI,
                UIWindowConst.GuildModalUI,
                UIWindowConst.TeamModalUI,
                UIWindowConst.AuctionModalUI,
                UIWindowConst.ShopModalUI,
                UIWindowConst.MailModalUI,
                UIWindowConst.ActivityModalUI,
                UIWindowConst.RankModalUI,
                UIWindowConst.GmModalUI,
            };

            for (int index = 0; index < windows.Length; index++)
            {
                GameObject root = MmoRuntimeUiFactory.CreateWindow(windows[index]);
                if (root != null)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, $"{ResourcesDir}/{windows[index]}.prefab");
                    Object.DestroyImmediate(root);
                }
            }

            BuildBootScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[UIPrefabBuilder] MMO Boot 场景与全部 15 个独立 UI Prefab 构建完成");
        }

        private static void BuildBootScene()
        {
            Scene bootScene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            GameObject mainObj = new GameObject("Main");
            mainObj.AddComponent<Main>();
            if (Object.FindObjectOfType<EventSystem>() == null)
            {
                GameObject esObj = new GameObject("EventSystem");
                esObj.AddComponent<EventSystem>();
                esObj.AddComponent<StandaloneInputModule>();
            }
            EditorSceneManager.SaveScene(bootScene, Path.Combine(ScenesDir, BootSceneName));
        }
    }
}
#endif
