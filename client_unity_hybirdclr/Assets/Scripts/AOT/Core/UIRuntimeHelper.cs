using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using SimpleRustActor.AOT.Constant;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.AOT.Core
{
    /*
     功能：供 HotUpdate 业务层调用的高性能运行时工具集，涵盖上海时区格式化、Newtonsoft.Json 解析 Portal 地址、
          滚动视图置底、PlayerPrefs 封装以及程序化棋盘/棋子高清纹理生成。
     */
    public static class UIRuntimeHelper
    {
        private static readonly TimeSpan ShanghaiOffset = TimeSpan.FromHours(TimeConst.ShanghaiUtcOffsetHours);
        private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Texture2D> GobanTexCache = new Dictionary<string, Texture2D>();

        /// <summary>返回当前 UTC 毫秒时间戳</summary>
        public static long NowUnixMs()
        {
            // 1. 获取当前 UTC 时间并转换为 Unix 毫秒时间戳
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        /// <summary>按固定 Asia/Shanghai (UTC+8) 时区格式化毫秒时间戳</summary>
        public static string FormatShanghaiTime(long epochMs, string format = null)
        {
            // 1. 非法时间戳返回统一占位文案
            if (epochMs <= 0) return TimeConst.InvalidTimePlaceholder;

            // 2. 转换至 UTC+8 时区并按目标格式串输出
            var dt = DateTimeOffset.FromUnixTimeMilliseconds(epochMs).ToOffset(ShanghaiOffset);
            return dt.ToString(string.IsNullOrEmpty(format) ? TimeConst.DateTimeFormat : format);
        }

        /// <summary>使用 Newtonsoft.Json 解析 Portal /game 返回的 JSON 并拼装 WebSocket 地址</summary>
        public static string ParsePortalGameWsUrl(string json)
        {
            // 1. 拦截空白响应文本
            if (string.IsNullOrWhiteSpace(json)) return string.Empty;

            // 2. 解析 JSON 中的 ip 与 port 字段，兼容 IPv6 方括号并拼接 ws:// 地址
            try
            {
                JObject obj = JObject.Parse(json);
                string ip = obj.Value<string>(NetConst.PortalJsonIpField);
                int port = obj.Value<int?>(NetConst.PortalJsonPortField) ?? 0;
                if (string.IsNullOrWhiteSpace(ip) || port <= 0)
                {
                    return string.Empty;
                }

                string host = ip.Contains(":") && !ip.StartsWith("[", StringComparison.Ordinal) ? $"[{ip}]" : ip;
                return $"{NetConst.WsProtocolPrefix}{host}:{port}{NetConst.WsPathSuffix}";
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UIRuntimeHelper] 解析 Portal 响应失败: {ex.Message}");
                return string.Empty;
            }
        }

        /// <summary>刷新布局并将 ScrollRect 滚动到底部</summary>
        public static void ScrollToBottom(ScrollRect scrollRect)
        {
            // 1. 校验滚动组件非空并强制刷新画布与内容布局
            if (scrollRect == null) return;

            Canvas.ForceUpdateCanvases();
            if (scrollRect.content != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.content);
            }

            // 2. 将纵向归一化滚动位置置零以滚动至最底部
            scrollRect.verticalNormalizedPosition = 0f;
        }

        /// <summary>强制刷新指定 RectTransform 布局</summary>
        public static void ForceRebuildLayout(RectTransform rect)
        {
            // 1. 校验非空并立即重建目标节点布局
            if (rect == null) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        }

        /// <summary>读取 PlayerPrefs 中持久化的字符串配置</summary>
        public static string GetPref(string key, string defaultValue = "")
        {
            // 1. 读取指定键名对应的字符串并兜底空串默认值
            return PlayerPrefs.GetString(key, defaultValue ?? string.Empty);
        }

        /// <summary>写入字符串配置至 PlayerPrefs 并立即落盘保存</summary>
        public static void SetPref(string key, string value)
        {
            // 1. 写入字符串键值并调用 Save 持久化到磁盘
            PlayerPrefs.SetString(key, value ?? string.Empty);
            PlayerPrefs.Save();
        }

        /// <summary>程序化生成抗锯齿五子棋木纹棋盘纹理（全部颜色与比例取自 UIThemeConst）</summary>
        public static Texture2D CreateGobanTexture(int boardSize, int texSize = UIThemeConst.DefaultGobanTextureSize)
        {
            // 1. 规范化棋盘路数与纹理分辨率，命中缓存则直接复用
            if (boardSize < UIThemeConst.MinBoardSize) boardSize = UIThemeConst.DefaultBoardSize;
            if (texSize < UIThemeConst.MinGobanTextureSize) texSize = UIThemeConst.DefaultGobanTextureSize;

            string key = $"{boardSize}_{texSize}";
            if (GobanTexCache.TryGetValue(key, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            // 2. 初始化像素缓冲、填充木纹底色与外框边线
            var tex = new Texture2D(texSize, texSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color32 bg32 = UIThemeConst.Hex32(UIThemeConst.GobanBgHex);
            Color32 line32 = UIThemeConst.Hex32(UIThemeConst.GobanGridHex);
            Color32 star32 = UIThemeConst.Hex32(UIThemeConst.GobanStarHex);
            Color32 border32 = UIThemeConst.Hex32(UIThemeConst.GobanBorderHex);

            var pixels = new Color32[texSize * texSize];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = bg32;

            int frameWidth = Mathf.Max(2, texSize / UIThemeConst.GobanFrameDivisor);
            for (int y = 0; y < texSize; y++)
            {
                for (int x = 0; x < texSize; x++)
                {
                    if (x < frameWidth || x >= texSize - frameWidth || y < frameWidth || y >= texSize - frameWidth)
                    {
                        pixels[y * texSize + x] = border32;
                    }
                }
            }

            // 3. 按棋盘边距与步长绘制全部纵横网格线
            float margin = texSize * UIThemeConst.GobanMarginRatio;
            float span = texSize - margin * 2f;
            float step = span / (boardSize - 1);
            int halfThickness = Mathf.Max(1, Mathf.RoundToInt(texSize / UIThemeConst.GobanLineWidthReference));

            for (int i = 0; i < boardSize; i++)
            {
                int pos = Mathf.RoundToInt(margin + i * step);
                int start = Mathf.RoundToInt(margin);
                int end = Mathf.RoundToInt(texSize - margin);

                for (int dy = -halfThickness; dy <= halfThickness; dy++)
                {
                    int py = Mathf.Clamp(pos + dy, 0, texSize - 1);
                    for (int px = start; px <= end; px++) pixels[py * texSize + px] = line32;
                }

                for (int dx = -halfThickness; dx <= halfThickness; dx++)
                {
                    int px = Mathf.Clamp(pos + dx, 0, texSize - 1);
                    for (int py = start; py <= end; py++) pixels[py * texSize + px] = line32;
                }
            }

            // 4. 计算天元与星位坐标并绘制实心星位圆点
            var stars = new List<Vector2Int>();
            if (boardSize == UIThemeConst.DefaultBoardSize)
            {
                stars.AddRange(UIThemeConst.Standard15StarPoints);
            }
            else if (boardSize % 2 == 1)
            {
                int mid = boardSize / 2;
                stars.Add(new Vector2Int(mid, mid));
            }

            float starRadius = texSize * UIThemeConst.GobanStarRadiusRatio;
            foreach (var s in stars)
            {
                float cx = margin + s.x * step;
                float cy = texSize - (margin + s.y * step);
                int minX = Mathf.Max(0, Mathf.FloorToInt(cx - starRadius - 1));
                int maxX = Mathf.Min(texSize - 1, Mathf.CeilToInt(cx + starRadius + 1));
                int minY = Mathf.Max(0, Mathf.FloorToInt(cy - starRadius - 1));
                int maxY = Mathf.Min(texSize - 1, Mathf.CeilToInt(cy + starRadius + 1));

                for (int py = minY; py <= maxY; py++)
                {
                    for (int px = minX; px <= maxX; px++)
                    {
                        float dist = Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
                        if (dist <= starRadius) pixels[py * texSize + px] = star32;
                    }
                }
            }

            // 5. 上传像素至 GPU 纹理、写入缓存并返回
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            GobanTexCache[key] = tex;
            return tex;
        }

        /// <summary>程序化生成抗锯齿圆形 Sprite（用于黑子、白子与最新落子红点）</summary>
        public static Sprite CreateCircleSprite(int size, string fillHex, string borderHex, float borderPx)
        {
            // 1. 规范化尺寸并尝试从 SpriteCache 命中缓存
            if (size < UIThemeConst.MinCircleSpriteSize) size = UIThemeConst.DefaultCircleSpriteSize;
            string key = $"circle_{size}_{fillHex}_{borderHex}_{borderPx:F1}";
            if (SpriteCache.TryGetValue(key, out Sprite cached) && cached != null)
            {
                return cached;
            }

            // 2. 解析填充色与边框色，逐像素按距圆心距离计算填充、描边与 1px 边缘抗锯齿
            Color fillColor = UIThemeConst.Hex(fillHex);
            Color borderColor = UIThemeConst.Hex(borderHex);

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float outerR = half - 1.0f;
            float innerR = Mathf.Max(0f, outerR - borderPx);

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d <= innerR)
                    {
                        pixels[y * size + x] = fillColor;
                    }
                    else if (d <= outerR)
                    {
                        float t = Mathf.Clamp01((d - innerR) / Mathf.Max(0.01f, borderPx));
                        pixels[y * size + x] = Color.Lerp(fillColor, borderColor, t);
                    }
                    else if (d <= outerR + 1.0f)
                    {
                        Color edge = borderPx > 0.01f ? borderColor : fillColor;
                        edge.a = Mathf.Clamp01(outerR + 1.0f - d) * edge.a;
                        pixels[y * size + x] = edge;
                    }
                    else
                    {
                        pixels[y * size + x] = Color.clear;
                    }
                }
            }

            // 3. 应用纹理像素、构建 Sprite 并写入缓存返回
            tex.SetPixels(pixels);
            tex.Apply(false, false);

            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), UIThemeConst.SpritePixelsPerUnit);
            SpriteCache[key] = sprite;
            return sprite;
        }
    }
}
