using SimpleRustActor.AOT.Constant;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.AOT.Core
{
    /*
     功能：全局中文字体供应器，优先加载微软雅黑/黑体动态字体并自动兜底替换默认无中文字库字体。
     */
    public static class FontManager
    {
        private static Font _defaultFont;

        public static Font DefaultFont
        {
            get
            {
                if (_defaultFont == null)
                {
                    _defaultFont = Resources.Load<Font>(UIThemeConst.DefaultFontResourcePath);
                }
                if (_defaultFont == null)
                {
                    _defaultFont = CreateDynamicChineseFont(UIThemeConst.DefaultDynamicFontSize);
                }
                return _defaultFont;
            }
        }

        /// <summary>按优先级从操作系统字体库创建支持完整中文的动态字体</summary>
        public static Font CreateDynamicChineseFont(int size)
        {
            // 1. 按候选列表从系统字体创建动态中文字体
            Font font = Font.CreateDynamicFontFromOSFont(UIThemeConst.PreferredChineseFonts, size);

            // 2. 若系统未命中任何候选字体，则回退至 Unity 内置字体
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>(UIThemeConst.BuiltinLegacyFontPath);
            }
            return font;
        }

        /// <summary>遍历 UI 子树并将缺失或默认内置字体替换为中文字体</summary>
        public static void ApplyFallbackFont(GameObject root)
        {
            // 1. 校验目标根节点与默认中文字体是否可用
            if (root == null) return;
            Font target = DefaultFont;
            if (target == null) return;

            // 2. 扫描子树内全部 Text 组件并替换空字体或无中文字库的默认字体
            var texts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                Font cur = texts[i].font;
                if (cur == null || cur.name == UIThemeConst.LegacyFontName || cur.name == UIThemeConst.ArialFontName)
                {
                    texts[i].font = target;
                }
            }
        }
    }
}
