using System;
using System.Collections.Generic;
using SimpleRustActor.AOT.Core;
using SimpleRustActor.HotUpdate.Constant;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.Core
{
    /*
     功能：UI 窗口管理器，负责注册纯 C# UI 类工厂、实例化 Resources/*.prefab、维护 Canvas sortingOrder 层级栈与统一生命周期驱动。
     */
    public static class UIManager
    {
        private static GameObject _uiRoot;
        private static int _seqIndex = UIOrderConst.MainBase;
        private static int _modalSeqIndex = UIOrderConst.ModalBase;

        private static readonly Dictionary<string, BaseUI> ActiveWindows = new Dictionary<string, BaseUI>();
        private static readonly Dictionary<string, Func<BaseUI>> WindowFactories = new Dictionary<string, Func<BaseUI>>();
        private static readonly List<BaseUI> TickSnapshot = new List<BaseUI>(16);

        public static int RegisteredCount => WindowFactories.Count;

        /// <summary>绑定全局 UI 根节点、复位主页面/弹窗层级计数器并清空活跃窗口表</summary>
        public static void Init(GameObject uiRoot)
        {
            // 1. 记录 UI 根节点并重置层级序号与活跃窗口字典
            _uiRoot = uiRoot;
            _seqIndex = UIOrderConst.MainBase;
            _modalSeqIndex = UIOrderConst.ModalBase;
            ActiveWindows.Clear();
        }

        /// <summary>注册指定窗口名对应的纯 C# 视图类构造工厂</summary>
        public static void Register<T>(string windowName) where T : BaseUI, new()
        {
            // 1. 将窗口名与无参构造委托写入工厂映射表
            WindowFactories[windowName] = () => new T();
        }

        /// <summary>每帧基于快照驱动所有当前存活窗口的 OnUpdate 回调</summary>
        public static void Tick(float dt)
        {
            // 1. 无活跃窗口时直接返回
            if (ActiveWindows.Count == 0) return;

            // 2. 拷贝活跃窗口快照后逐一驱动 OnUpdate，防止更新期间开关窗口引发迭代异常
            TickSnapshot.Clear();
            foreach (var kv in ActiveWindows)
            {
                TickSnapshot.Add(kv.Value);
            }
            for (int i = 0; i < TickSnapshot.Count; i++)
            {
                TickSnapshot[i].OnUpdate(dt);
            }
        }

        /// <summary>打开或置顶刷新指定窗口，首次打开时加载 Prefab 并执行 OnInit 与 OnShow</summary>
        public static BaseUI ShowWindow(string name, object args = null, int explicitOrder = 0, bool isModal = false)
        {
            // 1. 若窗口已打开则直接更新置顶层级并触发 OnShow 刷新
            if (ActiveWindows.TryGetValue(name, out BaseUI existing) && existing.GameObject != null)
            {
                existing.SetSortingOrder(NextOrder(explicitOrder, isModal));
                existing.OnShow(args);
                return existing;
            }

            // 2. 查找窗口工厂并从 Resources 加载实例化对应 Prefab
            if (!WindowFactories.TryGetValue(name, out Func<BaseUI> factory))
            {
                Debug.LogError($"[UIManager] 未注册的窗口类: {name}");
                return null;
            }

            GameObject go = Resources.Load<GameObject>(name) != null
                ? ResourceLoader.Instance.LoadAndInstantiate(name)
                : MmoRuntimeUiFactory.CreateWindow(name);
            if (go == null) return null;

            if (_uiRoot != null)
            {
                go.transform.SetParent(_uiRoot.transform, false);
            }

            // 3. 创建纯 C# 视图实例、绑定宿主与层级，并按序触发 OnInit 和 OnShow
            BaseUI instance = factory();
            instance.BindHost(name, go);
            ActiveWindows[name] = instance;
            instance.SetSortingOrder(NextOrder(explicitOrder, isModal));

            instance.OnInit();
            instance.OnShow(args);
            return instance;
        }

        /// <summary>以模态弹窗层级栈打开或刷新指定弹窗窗口</summary>
        public static BaseUI ShowModal(string name, object args = null, int explicitOrder = 0)
        {
            // 1. 复用 ShowWindow 并标记 isModal=true 以分配弹窗层级
            return ShowWindow(name, args, explicitOrder, true);
        }

        /// <summary>获取当前已打开的指定窗口实例，未打开则返回 null</summary>
        public static BaseUI GetWindow(string name)
        {
            // 1. 从活跃窗口字典查询对应视图实例
            return ActiveWindows.TryGetValue(name, out BaseUI win) ? win : null;
        }

        /// <summary>关闭并销毁指定名称的活跃窗口</summary>
        public static void HideWindow(string name)
        {
            // 1. 从活跃窗口字典查找并移除目标实例
            if (!ActiveWindows.TryGetValue(name, out BaseUI instance)) return;
            ActiveWindows.Remove(name);

            // 2. 触发 OnDestroy 解绑事件并销毁对应的 Unity GameObject
            GameObject go = instance.GameObject;
            instance.OnDestroy();
            if (go != null)
            {
                UnityEngine.Object.Destroy(go);
            }
        }

        /// <summary>关闭全部活跃窗口并复位主页面与弹窗层级序号</summary>
        public static void HideAllWindow()
        {
            // 1. 拷贝全部活跃窗口名称快照并逐一关闭销毁
            var keys = new List<string>(ActiveWindows.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                HideWindow(keys[i]);
            }

            // 2. 复位主页面与弹窗的基准 sortingOrder 计数器
            _seqIndex = UIOrderConst.MainBase;
            _modalSeqIndex = UIOrderConst.ModalBase;
        }

        /// <summary>计算下一个可用的 Canvas sortingOrder（优先使用显式层级）</summary>
        private static int NextOrder(int explicitOrder, bool isModal)
        {
            // 1. 若指定了显式正层级则直接使用，否则按弹窗/主页面各自递增分配
            if (explicitOrder > 0) return explicitOrder;
            if (isModal) return ++_modalSeqIndex;
            return ++_seqIndex;
        }
    }
}
