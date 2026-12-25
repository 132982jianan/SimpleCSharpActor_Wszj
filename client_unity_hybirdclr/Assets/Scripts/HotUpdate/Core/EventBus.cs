using System;
using System.Collections.Generic;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.Core
{
    /*
     功能：HotUpdate 内部领域事件总线，支持无参及强类型单参订阅、按 Owner 批量注销，彻底解耦模块与视图。
     */
    public static class EventBus
    {
        private struct Entry
        {
            public Delegate Handler;
            public object Owner;
        }

        private static readonly Dictionary<string, List<Entry>> Listeners = new Dictionary<string, List<Entry>>();

        /// <summary>注册无参事件监听器并可选绑定归属 Owner</summary>
        public static void On(string eventName, Action handler, object owner = null)
        {
            // 1. 将无参委托写入事件监听表
            AddEntry(eventName, handler, owner);
        }

        /// <summary>注册强类型单参事件监听器并可选绑定归属 Owner</summary>
        public static void On<T>(string eventName, Action<T> handler, object owner = null)
        {
            // 1. 将泛型单参委托写入事件监听表
            AddEntry(eventName, handler, owner);
        }

        /// <summary>派发无参领域事件给所有匹配订阅者</summary>
        public static void Emit(string eventName)
        {
            // 1. 检查事件名与订阅列表是否有效
            if (string.IsNullOrEmpty(eventName) || !Listeners.TryGetValue(eventName, out List<Entry> list) || list.Count == 0)
            {
                return;
            }

            // 2. 基于订阅快照遍历调用 Action 回调并做异常隔离
            var snapshot = new List<Entry>(list);
            for (int i = 0; i < snapshot.Count; i++)
            {
                if (snapshot[i].Handler is Action action)
                {
                    try
                    {
                        action();
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[EventBus] 处理事件 {eventName} 异常: {ex}");
                    }
                }
            }
        }

        /// <summary>派发携带强类型负载的领域事件（兼容无参订阅者）</summary>
        public static void Emit<T>(string eventName, T payload)
        {
            // 1. 检查事件名与订阅列表是否有效
            if (string.IsNullOrEmpty(eventName) || !Listeners.TryGetValue(eventName, out List<Entry> list) || list.Count == 0)
            {
                return;
            }

            // 2. 基于订阅快照依次触发强类型或无参回调并捕获异常
            var snapshot = new List<Entry>(list);
            for (int i = 0; i < snapshot.Count; i++)
            {
                try
                {
                    if (snapshot[i].Handler is Action<T> typedAction)
                    {
                        typedAction(payload);
                    }
                    else if (snapshot[i].Handler is Action plainAction)
                    {
                        plainAction();
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[EventBus] 处理事件 {eventName} 异常: {ex}");
                }
            }
        }

        /// <summary>按引用相等批量注销指定 Owner 注册的全部事件监听</summary>
        public static void OffOwner(object owner)
        {
            // 1. 忽略空 Owner
            if (owner == null) return;

            // 2. 遍历全部事件列表并倒序移除匹配 Owner 的条目
            foreach (var kv in Listeners)
            {
                List<Entry> list = kv.Value;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (ReferenceEquals(list[i].Owner, owner))
                    {
                        list.RemoveAt(i);
                    }
                }
            }
        }

        /// <summary>清空事件总线中的所有监听记录</summary>
        public static void ClearAll()
        {
            // 1. 清空全局事件映射字典
            Listeners.Clear();
        }

        /// <summary>向指定事件的监听列表追加委托条目</summary>
        private static void AddEntry(string eventName, Delegate handler, object owner)
        {
            // 1. 校验事件名与回调委托非空
            if (string.IsNullOrEmpty(eventName) || handler == null) return;

            // 2. 按需初始化事件对应的列表并追加订阅条目
            if (!Listeners.TryGetValue(eventName, out List<Entry> list))
            {
                list = new List<Entry>(4);
                Listeners[eventName] = list;
            }
            list.Add(new Entry { Handler = handler, Owner = owner });
        }
    }
}
