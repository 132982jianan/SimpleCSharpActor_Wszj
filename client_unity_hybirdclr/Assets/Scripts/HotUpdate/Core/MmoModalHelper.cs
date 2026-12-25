using System;
using SimpleRustActor.AOT.Core;
using SimpleRustActor.HotUpdate.Constant;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Core
{
    /*
     功能：标准 MMORPG 独立系统弹窗动态构建辅助工具（支持顶部页签栏、操作输入栏、可滚动内容列表与多操作按钮行）。
     */
    public static class MmoModalHelper
    {
        public static readonly Color ColCard = new Color(0.11f, 0.16f, 0.25f, 0.92f);
        public static readonly Color ColTabActive = new Color(0.94f, 0.65f, 0.14f, 1f);
        public static readonly Color ColTabNormal = new Color(0.18f, 0.23f, 0.34f, 0.95f);
        public static readonly Color ColBtnPrimary = new Color(0.16f, 0.50f, 0.88f, 1f);
        public static readonly Color ColBtnSuccess = new Color(0.14f, 0.68f, 0.45f, 1f);
        public static readonly Color ColBtnGold = new Color(0.94f, 0.65f, 0.14f, 1f);
        public static readonly Color ColBtnDanger = new Color(0.76f, 0.22f, 0.24f, 1f);
        public static readonly Color ColTextLight = new Color(0.96f, 0.97f, 1f, 1f);
        public static readonly Color ColTextMuted = new Color(0.68f, 0.76f, 0.88f, 1f);
        public static readonly Color ColTextDark = new Color(0.08f, 0.09f, 0.12f, 1f);

        private static Sprite _roundedRect;
        private static Sprite _roundedPill;

        private static Sprite RoundedRect
        {
            get
            {
                if (_roundedRect == null) _roundedRect = Resources.Load<Sprite>("UI/RoundedRect12");
                return _roundedRect;
            }
        }

        private static Sprite RoundedPill
        {
            get
            {
                if (_roundedPill == null) _roundedPill = Resources.Load<Sprite>("UI/RoundedPill");
                return _roundedPill;
            }
        }

        public static void ClearContainer(Transform container)
        {
            if (container == null) return;
            for (int index = container.childCount - 1; index >= 0; index--)
            {
                Transform child = container.GetChild(index);
                Button[] buttons = child.GetComponentsInChildren<Button>(true);
                for (int b = 0; b < buttons.Length; b++)
                {
                    buttons[b].onClick.RemoveAllListeners();
                }
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }

        public static Button AddTabButton(Transform tabBar, string label, bool active, Action onClick)
        {
            GameObject obj = CreateSlicedBox(tabBar, $"Tab_{label}", new Vector2(120f, 34f), active ? ColTabActive : ColTabNormal, usePill: true);
            LayoutElement le = obj.AddComponent<LayoutElement>();
            le.minWidth = 104f;
            le.preferredWidth = 122f;
            le.preferredHeight = 34f;
            Button btn = obj.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());
            CreateLabel(obj.transform, label, 14, active ? ColTextDark : ColTextLight, Vector2.zero, new Vector2(114f, 30f), TextAnchor.MiddleCenter);
            FontManager.ApplyFallbackFont(obj);
            return btn;
        }

        public static Button AddActionButton(Transform actionBar, string label, Color color, Action onClick, float width = 132f)
        {
            GameObject obj = CreateSlicedBox(actionBar, $"Act_{label}", new Vector2(width, 34f), color, usePill: true);
            LayoutElement le = obj.AddComponent<LayoutElement>();
            le.minWidth = width;
            le.preferredWidth = width;
            le.preferredHeight = 34f;
            Button btn = obj.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());
            Color textColor = color == ColBtnGold ? ColTextDark : ColTextLight;
            CreateLabel(obj.transform, label, 13, textColor, Vector2.zero, new Vector2(width - 10f, 30f), TextAnchor.MiddleCenter);
            FontManager.ApplyFallbackFont(obj);
            return btn;
        }

        public static InputField AddActionInput(Transform actionBar, string placeholder, float width = 220f, string initialValue = "")
        {
            GameObject obj = CreateSlicedBox(actionBar, "ActionInput", new Vector2(width, 34f), new Color(0.05f, 0.08f, 0.14f, 0.98f), usePill: false);
            LayoutElement le = obj.AddComponent<LayoutElement>();
            le.minWidth = width;
            le.preferredWidth = width;
            le.preferredHeight = 34f;
            InputField input = obj.AddComponent<InputField>();
            Text textComp = CreateLabel(obj.transform, string.Empty, 14, ColTextLight, Vector2.zero, new Vector2(width - 16f, 28f), TextAnchor.MiddleLeft);
            Text phComp = CreateLabel(obj.transform, placeholder, 13, ColTextMuted, Vector2.zero, new Vector2(width - 16f, 28f), TextAnchor.MiddleLeft);
            input.textComponent = textComp;
            input.placeholder = phComp;
            input.text = initialValue ?? string.Empty;
            FontManager.ApplyFallbackFont(obj);
            return input;
        }

        public static void AddInfoRow(Transform listContent, string title, string subtitle = "", float height = 50f)
        {
            GameObject row = CreateSlicedBox(listContent, "InfoRow", new Vector2(780f, height), ColCard, usePill: false);
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredWidth = 780f;
            le.preferredHeight = height;

            if (string.IsNullOrEmpty(subtitle))
            {
                CreateLabel(row.transform, title, 14, ColTextLight, new Vector2(0f, 0f), new Vector2(740f, height - 8f), TextAnchor.MiddleLeft);
            }
            else
            {
                CreateLabel(row.transform, title, 15, ColTextLight, new Vector2(0f, 10f), new Vector2(740f, 22f), TextAnchor.MiddleLeft);
                CreateLabel(row.transform, subtitle, 12, ColTextMuted, new Vector2(0f, -12f), new Vector2(740f, 20f), TextAnchor.MiddleLeft);
            }
            FontManager.ApplyFallbackFont(row);
        }

        public static void AddActionRow(
            Transform listContent,
            string title,
            string subtitle,
            string btn1Label,
            Color btn1Color,
            Action btn1Action,
            string btn2Label = null,
            Color? btn2Color = null,
            Action btn2Action = null)
        {
            GameObject row = CreateSlicedBox(listContent, "ActionRow", new Vector2(780f, 58f), ColCard, usePill: false);
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredWidth = 780f;
            le.preferredHeight = 58f;

            float textWidth = string.IsNullOrEmpty(btn2Label) ? 590f : 480f;
            float textOffsetX = -(780f - textWidth) * 0.5f + 16f;
            CreateLabel(row.transform, title, 15, ColTextLight, new Vector2(textOffsetX, 11f), new Vector2(textWidth, 24f), TextAnchor.MiddleLeft);
            CreateLabel(row.transform, subtitle, 12, ColTextMuted, new Vector2(textOffsetX, -12f), new Vector2(textWidth, 20f), TextAnchor.MiddleLeft);

            if (!string.IsNullOrEmpty(btn1Label))
            {
                float b1X = string.IsNullOrEmpty(btn2Label) ? 316f : 206f;
                GameObject b1Obj = CreateSlicedBox(row.transform, "Btn1", new Vector2(104f, 34f), btn1Color, usePill: true);
                b1Obj.GetComponent<RectTransform>().anchoredPosition = new Vector2(b1X, 0f);
                Button b1 = b1Obj.AddComponent<Button>();
                b1.interactable = btn1Action != null;
                if (btn1Action != null)
                {
                    b1.onClick.AddListener(() => btn1Action.Invoke());
                }
                Color textColor = btn1Action == null
                    ? ColTextMuted
                    : (btn1Color == ColBtnGold ? ColTextDark : ColTextLight);
                CreateLabel(b1Obj.transform, btn1Label, 13, textColor, Vector2.zero, new Vector2(96f, 30f), TextAnchor.MiddleCenter);
            }

            if (!string.IsNullOrEmpty(btn2Label))
            {
                Color c2 = btn2Color ?? ColBtnDanger;
                GameObject b2Obj = CreateSlicedBox(row.transform, "Btn2", new Vector2(104f, 34f), c2, usePill: true);
                b2Obj.GetComponent<RectTransform>().anchoredPosition = new Vector2(320f, 0f);
                Button b2 = b2Obj.AddComponent<Button>();
                b2.onClick.AddListener(() => btn2Action?.Invoke());
                CreateLabel(b2Obj.transform, btn2Label, 13, c2 == ColBtnGold ? ColTextDark : ColTextLight, Vector2.zero, new Vector2(96f, 30f), TextAnchor.MiddleCenter);
            }

            FontManager.ApplyFallbackFont(row);
        }

        private static GameObject CreateSlicedBox(Transform parent, string name, Vector2 size, Color color, bool usePill)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<RectTransform>().sizeDelta = size;
            Image img = obj.GetComponent<Image>();
            img.color = color;
            Sprite sp = usePill ? RoundedPill : RoundedRect;
            if (sp != null)
            {
                img.sprite = sp;
                img.type = Image.Type.Sliced;
            }
            return obj;
        }

        private static Text CreateLabel(Transform parent, string content, int fontSize, Color color, Vector2 pos, Vector2 size, TextAnchor anchor)
        {
            GameObject obj = new GameObject("Text", typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            Text text = obj.GetComponent<Text>();
            text.text = content ?? string.Empty;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }
    }
}
