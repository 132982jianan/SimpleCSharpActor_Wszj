using UnityEngine;

namespace SimpleRustActor.AOT.Constant
{
    /*
     功能：「清风棋亭」主题色值、画布基准尺寸、中文字体回退链与五子棋盘面几何常量总表（AOT / HotUpdate / Editor 共享）。
     */
    public static class UIThemeConst
    {
        // ==================== 画布与字体规范 ====================
        public const float ReferenceWidth = 1280f;
        public const float ReferenceHeight = 720f;
        public const float CanvasMatchWidthOrHeight = 0.5f;

        public const string DefaultFontResourcePath = "Fonts/DefaultChineseFont";
        public const int DefaultDynamicFontSize = 18;
        public const string BuiltinLegacyFontPath = "LegacyRuntime.ttf";
        public const string LegacyFontName = "LegacyRuntime";
        public const string ArialFontName = "Arial";

        public static readonly string[] PreferredChineseFonts =
        {
            "Microsoft YaHei",
            "Microsoft YaHei UI",
            "SimHei",
            "PingFang SC",
            "Arial",
        };

        // ==================== 「清风棋亭」主题色值 ====================
        public const string BgPrimaryHex = "#0F172A";
        public const string BgSecondaryHex = "#1F2937";
        public const string CardSurfaceHex = "#1E293B";
        public const string CardInnerHex = "#0F172A";
        public const string BorderSubtleHex = "#334155";
        public const string InputSurfaceHex = "#0B1220";

        public const string AccentAmberHex = "#F59E0B";
        public const string AccentAmberLightHex = "#FBBF24";
        public const string AccentEmeraldHex = "#34D399";
        public const string AccentEmeraldDarkHex = "#059669";
        public const string AccentSlateBtnHex = "#334155";
        public const string AccentBlueHex = "#38BDF8";

        public const string DangerHex = "#DC2626";
        public const string DangerBrightHex = "#EF4444";
        public const string DangerSoftHex = "#F87171";

        public const string TextPrimaryHex = "#F1F5F9";
        public const string TextSecondaryHex = "#CBD5E1";
        public const string TextMutedHex = "#94A3B8";
        public const string TextDarkHex = "#0F172A";

        // Toast 背景色
        public const string ToastInfoBgHex = "#1E3A5F";
        public const string ToastOkBgHex = "#065F46";
        public const string ToastErrorBgHex = "#7F1D1D";

        // 棋盘与棋子色值
        public const string GobanBgHex = "#E5B974";
        public const string GobanBorderHex = "#D4A256";
        public const string GobanGridHex = "#5B3B14";
        public const string GobanStarHex = "#4B2F0E";

        public const string PieceBlackFillHex = "#18181B";
        public const string PieceBlackBorderHex = "#000000";
        public const string PieceWhiteFillHex = "#F8FAFC";
        public const string PieceWhiteBorderHex = "#94A3B8";
        public const string LastMoveDotFillHex = "#EF4444";
        public const string LastMoveDotBorderHex = "#FFFFFF";

        // ==================== 棋盘与程序化纹理参数 ====================
        public const int DefaultBoardSize = 15;
        public const int MinBoardSize = 5;
        public const int MinGobanTextureSize = 256;
        public const int DefaultGobanTextureSize = 600;
        public const int GobanFrameDivisor = 150;
        public const float GobanMarginRatio = 0.05f;
        public const float GobanLineWidthReference = 600f;
        public const float GobanStarRadiusRatio = 4.5f / 600f;

        public const int MinCircleSpriteSize = 16;
        public const int DefaultCircleSpriteSize = 64;
        public const int LastMoveDotSpriteSize = 24;
        public const float PieceBorderPx = 2.0f;
        public const float LastMoveDotBorderPx = 1.5f;
        public const float SpritePixelsPerUnit = 100f;

        public static readonly Vector2Int[] Standard15StarPoints =
        {
            new Vector2Int(3, 3),
            new Vector2Int(11, 3),
            new Vector2Int(7, 7),
            new Vector2Int(3, 11),
            new Vector2Int(11, 11),
        };

        /// <summary>按 Hex 字符串与透明度解析 Unity Color</summary>
        public static Color Hex(string hex, float alpha = 1f)
        {
            // 1. 解析十六进制颜色字符串并覆写透明度通道
            ColorUtility.TryParseHtmlString(hex, out Color color);
            color.a = alpha;
            return color;
        }

        /// <summary>按 Hex 字符串解析不透明 Color32</summary>
        public static Color32 Hex32(string hex)
        {
            // 1. 解析为不透明 Color 后隐式转换为 Color32
            return Hex(hex, 1f);
        }
    }
}
