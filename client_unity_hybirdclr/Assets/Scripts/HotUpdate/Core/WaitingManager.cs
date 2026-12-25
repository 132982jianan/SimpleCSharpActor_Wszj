using SimpleRustActor.AOT.Core;
using SimpleRustActor.HotUpdate.Constant;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Core
{
    /*
     功能：全局防穿透加载遮罩管理器（登录握手、断线重连期间展示状态提示）。
     */
    public static class WaitingManager
    {
        private static GameObject _uiRoot;
        private static GameObject _waitingGo;
        private static Text _tipText;

        /// <summary>绑定全局 UI 根节点并清理历史等待遮罩实例</summary>
        public static void Init(GameObject uiRoot)
        {
            // 1. 记录 UI 根节点并销毁可能残留的旧遮罩节点
            _uiRoot = uiRoot;
            Destroy();
        }

        /// <summary>显示全屏加载遮罩并更新提示文案（首次调用时懒实例化 Prefab）</summary>
        public static void Show(string tip)
        {
            // 1. 首次使用时优先加载 WaitingUI Prefab，缺失时自动回退运行时动态构建
            if (_waitingGo == null)
            {
                _waitingGo = Resources.Load<GameObject>(UIWindowConst.WaitingUI) != null
                    ? ResourceLoader.Instance.LoadAndInstantiate(UIWindowConst.WaitingUI)
                    : MmoRuntimeUiFactory.CreateWindow(UIWindowConst.WaitingUI);
                if (_waitingGo == null) return;

                if (_uiRoot != null)
                {
                    _waitingGo.transform.SetParent(_uiRoot.transform, false);
                }

                var canvas = _waitingGo.GetComponent<Canvas>();
                if (canvas != null)
                {
                    canvas.sortingOrder = UIOrderConst.Waiting;
                }

                var refs = _waitingGo.GetComponent<UIReferenceCollector>();
                _tipText = refs != null ? refs.Get<Text>(UIRefKeyConst.Waiting.TipText) : null;
            }

            // 2. 激活遮罩节点并刷新提示文案（空串使用默认提示）
            _waitingGo.SetActive(true);
            if (_tipText != null)
            {
                _tipText.text = string.IsNullOrEmpty(tip) ? "请稍候..." : tip;
            }
        }

        /// <summary>隐藏当前等待遮罩（保留实例以便后续快速复用）</summary>
        public static void Hide()
        {
            // 1. 若遮罩节点已创建则置为非激活状态
            if (_waitingGo != null)
            {
                _waitingGo.SetActive(false);
            }
        }

        /// <summary>销毁等待遮罩实例并清空缓存引用</summary>
        public static void Destroy()
        {
            // 1. 销毁遮罩 GameObject 并置空节点与文本引用
            if (_waitingGo != null)
            {
                UnityEngine.Object.Destroy(_waitingGo);
                _waitingGo = null;
                _tipText = null;
            }
        }
    }
}
