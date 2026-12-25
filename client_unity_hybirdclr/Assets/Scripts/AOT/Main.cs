using SimpleRustActor.AOT.Core;
using SimpleRustActor.AOT.HotUpdate;
using SimpleRustActor.AOT.Network;
using UnityEngine;

namespace SimpleRustActor.AOT
{
    /*
     功能：Unity HybridCLR 客户端启动入口（挂载于 Boot.unity 的 Main 根节点），
          负责预热 AOT 基础设施底座、通过 HotUpdateBootstrap 拉起 HotUpdate.GameApp 并驱动每帧更新与退出清理。
     */
    public class Main : MonoBehaviour
    {
        public static GameObject UIRoot { get; private set; }

        /// <summary>初始化全局 UI 根节点并预热 AOT 基础设施单例</summary>
        private void Awake()
        {
            // 1. 记录全局常驻 UI 根节点并设为跨场景不销毁
            UIRoot = gameObject;
            DontDestroyOnLoad(gameObject);

            // 2. 预热字体、资源加载与网络管理等 AOT 单例底座
            _ = FontManager.DefaultFont;
            _ = ResourceLoader.Instance;
            _ = HttpManager.Instance;
            _ = WebSocketManager.Instance;
        }

        /// <summary>拉起热更新引导器并启动 HotUpdate.GameApp</summary>
        private void Start()
        {
            // 1. 通过热更引导器加载程序集并触发热更入口启动
            HotUpdateBootstrap.Instance.StartHotUpdate();
        }

        /// <summary>每帧驱动热更新业务主循环</summary>
        private void Update()
        {
            // 1. 将帧间隔时间透传给热更引导器执行业务 Tick
            HotUpdateBootstrap.Instance.Tick(Time.deltaTime);
        }

        /// <summary>应用退出时通知热更新层执行停机清理</summary>
        private void OnApplicationQuit()
        {
            // 1. 触发热更新引导器退出清理流程
            HotUpdateBootstrap.Instance.Shutdown();
        }

        /// <summary>根节点销毁时兜底通知热更新层执行清理</summary>
        private void OnDestroy()
        {
            // 1. 触发热更新引导器退出清理流程
            HotUpdateBootstrap.Instance.Shutdown();
        }
    }
}
