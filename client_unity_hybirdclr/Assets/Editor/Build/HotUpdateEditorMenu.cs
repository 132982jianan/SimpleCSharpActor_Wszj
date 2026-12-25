using SimpleRustActor.AOT.Constant;
using UnityEditor;
using UnityEngine;

namespace SimpleRustActor.Editor.Build
{
    /*
     功能：Unity Editor 调试模式切换菜单，支持在「直跑 HotUpdate 源码」与「Play 前校验 HotUpdate.dll.bytes」之间一键切换。
     */
    public static class HotUpdateEditorMenu
    {
        private const string ToggleVerifyMenuPath = "Tools/SimpleRustActor/HotUpdate/Verify Compiled DLL On Play";

        /// <summary>切换编辑器 Play 前是否校验编译产物 HotUpdate.dll.bytes 的开关</summary>
        [MenuItem(ToggleVerifyMenuPath)]
        private static void ToggleVerifyCompiledDllOnPlay()
        {
            // 1. 读取当前开关状态并取反写入 EditorPrefs
            bool next = !EditorPrefs.GetBool(HotUpdateConst.EditorVerifyDllPrefKey, false);
            EditorPrefs.SetBool(HotUpdateConst.EditorVerifyDllPrefKey, next);

            // 2. 输出切换后的调试模式日志
            Debug.Log($"[HotUpdateEditorMenu] Editor Play 前校验 HotUpdate.dll.bytes 已切换为: {(next ? "开启" : "关闭（纯源码直跑）")}");
        }

        /// <summary>刷新菜单项勾选状态以反映当前 EditorPrefs 配置</summary>
        [MenuItem(ToggleVerifyMenuPath, true)]
        private static bool ToggleVerifyCompiledDllOnPlayValidate()
        {
            // 1. 同步菜单勾选标记并返回可用状态
            Menu.SetChecked(ToggleVerifyMenuPath, EditorPrefs.GetBool(HotUpdateConst.EditorVerifyDllPrefKey, false));
            return true;
        }
    }
}
