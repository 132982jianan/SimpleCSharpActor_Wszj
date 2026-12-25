using System;
using System.Collections.Generic;
using SimpleRustActor.AOT.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Core
{
    /*
     功能：HotUpdate 纯 C# UI 视图基类，基于 AOT 层的 UIReferenceCollector 按语义 Key 强类型获取控件，
          并集中托管按钮/输入框委托与 EventBus 订阅，销毁时统一自动解绑。
     */
    public abstract class BaseUI
    {
        public string Name { get; private set; }
        public GameObject GameObject { get; private set; }
        public Transform Transform { get; private set; }
        protected UIReferenceCollector Refs { get; private set; }

        private readonly List<Button> _boundButtons = new List<Button>();
        private readonly List<InputField> _boundInputs = new List<InputField>();

        /// <summary>绑定实例化后的窗口宿主 GameObject、Transform 与控件引用收集器</summary>
        public void BindHost(string name, GameObject go)
        {
            // 1. 缓存窗口名称、宿主节点、Transform 以及 UIReferenceCollector 组件
            Name = name;
            GameObject = go;
            Transform = go.transform;
            Refs = go.GetComponent<UIReferenceCollector>();
        }

        /// <summary>设置当前窗口独立 Canvas 的渲染排序层级</summary>
        public void SetSortingOrder(int order)
        {
            // 1. 校验宿主对象并更新其 Canvas.sortingOrder
            if (GameObject == null) return;
            var canvas = GameObject.GetComponent<Canvas>();
            if (canvas != null)
            {
                canvas.sortingOrder = order;
            }
        }

        /// <summary>窗口首次实例化完成时的初始化生命周期钩子（供子类重写）</summary>
        public virtual void OnInit()
        {
            // 1. 默认空实现，子类可重写以缓存控件引用与绑定事件
        }

        /// <summary>窗口每次打开或置顶刷新时的生命周期钩子（供子类重写）</summary>
        public virtual void OnShow(object args = null)
        {
            // 1. 默认空实现，子类可重写以接收打开参数并刷新界面
        }

        /// <summary>窗口存活期间的每帧更新钩子（供子类重写）</summary>
        public virtual void OnUpdate(float dt)
        {
            // 1. 默认空实现，子类可重写以驱动计时器或动画逻辑
        }

        /// <summary>销毁窗口前统一注销 EventBus 订阅、清理托管 UI 监听并释放节点引用</summary>
        public virtual void OnDestroy()
        {
            // 1. 批量注销以当前窗口为 Owner 的全部领域事件监听
            EventBus.OffOwner(this);

            // 2. 清理全部托管按钮的点击监听与输入框的提交监听
            for (int i = 0; i < _boundButtons.Count; i++)
            {
                if (_boundButtons[i] != null)
                {
                    _boundButtons[i].onClick.RemoveAllListeners();
                }
            }
            _boundButtons.Clear();

            for (int i = 0; i < _boundInputs.Count; i++)
            {
                if (_boundInputs[i] != null)
                {
                    _boundInputs[i].onEndEdit.RemoveAllListeners();
                }
            }
            _boundInputs.Clear();

            // 3. 置空宿主对象与引用收集器引用，协助 GC 回收
            GameObject = null;
            Transform = null;
            Refs = null;
        }

        /// <summary>按语义 Key 从 UIReferenceCollector 获取强类型控件组件</summary>
        protected T Get<T>(string key) where T : Component
        {
            // 1. 校验引用收集器存在，缺失时输出告警
            if (Refs == null)
            {
                Debug.LogWarning($"[{Name}] 缺少 UIReferenceCollector 组件");
                return null;
            }

            // 2. 按 Key 提取目标组件，缺失时记录告警并返回结果
            T comp = Refs.Get<T>(key);
            if (comp == null)
            {
                Debug.LogWarning($"[{Name}] 未找到组件 Key={key}, Type={typeof(T).Name}");
            }
            return comp;
        }

        /// <summary>按语义 Key 获取绑定的 GameObject 节点</summary>
        protected GameObject GetGameObject(string key)
        {
            // 1. 通过引用收集器查询对应的 GameObject
            return Refs != null ? Refs.GetGameObject(key) : null;
        }

        /// <summary>按语义 Key 获取绑定的 Transform 组件</summary>
        protected Transform GetTransform(string key)
        {
            // 1. 通过引用收集器查询对应的 Transform
            return Refs != null ? Refs.GetTransform(key) : null;
        }

        /// <summary>按语义 Key 获取 RectTransform 组件</summary>
        protected RectTransform GetRect(string key)
        {
            // 1. 调用泛型 Get 提取 RectTransform
            return Get<RectTransform>(key);
        }

        /// <summary>按语义 Key 获取 Text 组件</summary>
        protected Text GetText(string key)
        {
            // 1. 调用泛型 Get 提取 Text
            return Get<Text>(key);
        }

        /// <summary>按语义 Key 获取 Button 组件</summary>
        protected Button GetButton(string key)
        {
            // 1. 调用泛型 Get 提取 Button
            return Get<Button>(key);
        }

        /// <summary>按语义 Key 获取 InputField 组件</summary>
        protected InputField GetInput(string key)
        {
            // 1. 调用泛型 Get 提取 InputField
            return Get<InputField>(key);
        }

        /// <summary>按语义 Key 获取 Image 组件</summary>
        protected Image GetImage(string key)
        {
            // 1. 调用泛型 Get 提取 Image
            return Get<Image>(key);
        }

        /// <summary>按语义 Key 获取 RawImage 组件</summary>
        protected RawImage GetRawImage(string key)
        {
            // 1. 调用泛型 Get 提取 RawImage
            return Get<RawImage>(key);
        }

        /// <summary>按语义 Key 获取 ScrollRect 组件</summary>
        protected ScrollRect GetScrollRect(string key)
        {
            // 1. 调用泛型 Get 提取 ScrollRect
            return Get<ScrollRect>(key);
        }

        /// <summary>从克隆的列表项节点上提取其局部 UIReferenceCollector</summary>
        protected static UIReferenceCollector GetItemCollector(GameObject itemGo)
        {
            // 1. 判空后获取列表项节点的 UIReferenceCollector 组件
            return itemGo != null ? itemGo.GetComponent<UIReferenceCollector>() : null;
        }

        /// <summary>绑定按钮点击回调并纳入窗口托管清单以便销毁时自动解绑</summary>
        protected void AddClickListener(Button btn, UnityAction handler)
        {
            // 1. 参数校验后注册 onClick 监听并加入托管列表
            if (btn == null || handler == null) return;
            btn.onClick.AddListener(handler);
            _boundButtons.Add(btn);
        }

        /// <summary>绑定输入框结束编辑回调并纳入窗口托管清单以便销毁时自动解绑</summary>
        protected void AddInputEndEditListener(InputField input, UnityAction<string> handler)
        {
            // 1. 参数校验后注册 onEndEdit 监听并加入托管列表
            if (input == null || handler == null) return;
            input.onEndEdit.AddListener(handler);
            _boundInputs.Add(input);
        }

        /// <summary>订阅无参领域事件并自动关联当前窗口为 Owner</summary>
        protected void AddEventListener(string eventName, Action handler)
        {
            // 1. 委托 EventBus 注册无参事件监听并绑定 this 作为 Owner
            EventBus.On(eventName, handler, this);
        }

        /// <summary>订阅强类型单参领域事件并自动关联当前窗口为 Owner</summary>
        protected void AddEventListener<T>(string eventName, Action<T> handler)
        {
            // 1. 委托 EventBus 注册强类型事件监听并绑定 this 作为 Owner
            EventBus.On(eventName, handler, this);
        }

        /// <summary>销毁容器下除保留模板外的所有动态子节点，并提前清理子节点按钮事件</summary>
        protected static void ClearDynamicChildren(Transform parentTf, string keepName)
        {
            // 1. 校验父容器非空
            if (parentTf == null) return;

            // 2. 倒序遍历子节点，跳过保留模板，先解绑按钮监听再销毁对象
            for (int i = parentTf.childCount - 1; i >= 0; i--)
            {
                Transform child = parentTf.GetChild(i);
                if (child.name == keepName) continue;

                var btns = child.gameObject.GetComponentsInChildren<Button>(true);
                for (int j = 0; j < btns.Length; j++)
                {
                    btns[j].onClick.RemoveAllListeners();
                }
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }
    }
}
