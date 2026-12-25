using SimpleRustActor.AOT.Constant;
using SimpleRustActor.AOT.Core;
using SimpleRustActor.HotUpdate.Constant;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Core
{
    /*
     功能：全局顶部提示条管理器，支持 Info / Ok / Error 三色样式展示与定时自动销毁。
     */
    public static class ToastManager
    {
        private static GameObject _uiRoot;
        private static GameObject _activeToastGo;
        private static float _remainSeconds;
        private static int _topOrder = UIOrderConst.Toast;

        /// <summary>绑定全局 UI 根节点并重置提示条状态与层级计数</summary>
        public static void Init(GameObject uiRoot)
        {
            // 1. 记录 UI 根节点、清理残留提示条并复位基准排序值
            _uiRoot = uiRoot;
            Clear();
            _topOrder = UIOrderConst.Toast;
        }

        /// <summary>在屏幕顶部展示指定样式与停留时长的提示条（自动替换旧提示）</summary>
        public static void Show(string message, ToastKindConst kind = ToastKindConst.Info, float duration = GameConst.ToastDurationSeconds)
        {
            // 1. 拦截空文案并清除当前正在展示的旧提示条
            if (string.IsNullOrEmpty(message)) return;
            Clear();

            // 2. 实例化 ToastUI Prefab、挂入 UI 根节点并递增置顶层级
            GameObject go = ResourceLoader.Instance.LoadAndInstantiate(UIWindowConst.ToastUI);
            if (go == null) return;

            if (_uiRoot != null)
            {
                go.transform.SetParent(_uiRoot.transform, false);
            }

            _topOrder++;
            var canvas = go.GetComponent<Canvas>();
            if (canvas != null)
            {
                canvas.sortingOrder = _topOrder;
            }

            // 3. 按提示类型着色背景与强调色条，写入文案并启动自动销毁倒计时
            var refs = go.GetComponent<UIReferenceCollector>();
            if (refs != null)
            {
                Image bg = refs.Get<Image>(UIRefKeyConst.Toast.CardBg);
                Image accent = refs.Get<Image>(UIRefKeyConst.Toast.AccentImg);
                Text label = refs.Get<Text>(UIRefKeyConst.Toast.MessageText);

                if (bg != null) bg.color = ResolveBgColor(kind);
                if (accent != null) accent.color = ResolveAccentColor(kind);
                if (label != null) label.text = message;
            }

            _activeToastGo = go;
            _remainSeconds = duration > 0f ? duration : GameConst.ToastDurationSeconds;
        }

        /// <summary>立即销毁当前活跃的提示条并清零倒计时</summary>
        public static void Clear()
        {
            // 1. 若存在活跃提示条对象则销毁并置空，同时重置剩余时间
            if (_activeToastGo != null)
            {
                UnityEngine.Object.Destroy(_activeToastGo);
                _activeToastGo = null;
            }
            _remainSeconds = 0f;
        }

        /// <summary>每帧扣减活跃提示条剩余展示时间，到期后自动销毁</summary>
        public static void Tick(float dt)
        {
            // 1. 仅在有活跃提示条时扣减倒计时，归零后调用 Clear 销毁
            if (_activeToastGo == null) return;
            _remainSeconds -= dt;
            if (_remainSeconds <= 0f)
            {
                Clear();
            }
        }

        /// <summary>根据提示级别解析对应的卡片背景色</summary>
        private static Color ResolveBgColor(ToastKindConst kind)
        {
            // 1. 按 Ok / Error / Info 分支返回主题对应的半透明背景色
            switch (kind)
            {
                case ToastKindConst.Ok:
                    return UIThemeConst.Hex(UIThemeConst.ToastOkBgHex, 0.96f);
                case ToastKindConst.Error:
                    return UIThemeConst.Hex(UIThemeConst.ToastErrorBgHex, 0.96f);
                default:
                    return UIThemeConst.Hex(UIThemeConst.ToastInfoBgHex, 0.96f);
            }
        }

        /// <summary>根据提示级别解析对应的左侧强调色条颜色</summary>
        private static Color ResolveAccentColor(ToastKindConst kind)
        {
            // 1. 按 Ok / Error / Info 分支返回主题强调色
            switch (kind)
            {
                case ToastKindConst.Ok:
                    return UIThemeConst.Hex(UIThemeConst.AccentEmeraldHex, 0.95f);
                case ToastKindConst.Error:
                    return UIThemeConst.Hex(UIThemeConst.DangerBrightHex, 0.95f);
                default:
                    return UIThemeConst.Hex(UIThemeConst.AccentAmberHex, 0.85f);
            }
        }
    }
}
