using System;
using System.Collections.Generic;
using UnityEngine;

namespace SimpleRustActor.AOT.Core
{
    /*
     功能：挂载于 UI Prefab 根节点与列表项模板的轻量控件引用收集器（位于 AOT 层），
          供 HotUpdate 层通过强类型泛型 Get<T>(key) 与常量 Key 直接获取控件引用，消除层级路径硬编码。
     */
    [DisallowMultipleComponent]
    public class UIReferenceCollector : MonoBehaviour
    {
        [Serializable]
        public struct ReferenceEntry
        {
            public string key;
            public UnityEngine.Object target;
        }

        [SerializeField]
        private List<ReferenceEntry> entries = new List<ReferenceEntry>();

        private Dictionary<string, UnityEngine.Object> _cache;

        /// <summary>懒构建语义 Key 到 UnityEngine.Object 的字典查找缓存</summary>
        private void EnsureCache()
        {
            // 1. 若缓存已就绪则直接返回
            if (_cache != null) return;

            // 2. 遍历序列化列表，将非空 Key 与有效引用填入字典
            _cache = new Dictionary<string, UnityEngine.Object>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (!string.IsNullOrEmpty(e.key) && e.target != null)
                {
                    _cache[e.key] = e.target;
                }
            }
        }

        /// <summary>按语义 Key 获取绑定的 UnityEngine.Object 引用</summary>
        public UnityEngine.Object Get(string key)
        {
            // 1. 校验 Key 非空并确保字典缓存已构建
            if (string.IsNullOrEmpty(key)) return null;
            EnsureCache();

            // 2. 查表返回目标对象引用
            return _cache.TryGetValue(key, out UnityEngine.Object obj) ? obj : null;
        }

        /// <summary>按语义 Key 获取强类型组件实例</summary>
        public T Get<T>(string key) where T : Component
        {
            // 1. 按 Key 查询底层对象，缺失则返回 null
            UnityEngine.Object obj = Get(key);
            if (obj == null) return null;

            // 2. 依次尝试直接类型匹配、从 GameObject 获取或从同节点 Component 获取
            if (obj is T typed) return typed;
            if (obj is GameObject go) return go.GetComponent<T>();
            if (obj is Component comp) return comp.GetComponent<T>();
            return null;
        }

        /// <summary>按语义 Key 获取关联的 GameObject</summary>
        public GameObject GetGameObject(string key)
        {
            // 1. 查询引用对象并按 GameObject 或 Component.gameObject 提取节点
            UnityEngine.Object obj = Get(key);
            if (obj is GameObject go) return go;
            if (obj is Component comp) return comp.gameObject;
            return null;
        }

        /// <summary>按语义 Key 获取关联的 Transform</summary>
        public Transform GetTransform(string key)
        {
            // 1. 查询引用对象并提取对应的 Transform 组件
            UnityEngine.Object obj = Get(key);
            if (obj is Transform tf) return tf;
            if (obj is Component comp) return comp.transform;
            if (obj is GameObject go) return go.transform;
            return null;
        }

#if UNITY_EDITOR
        /// <summary>Editor 专用：清空序列化引用列表</summary>
        public void ClearEntries()
        {
            // 1. 清空序列化条目列表并失效运行时缓存
            entries.Clear();
            _cache = null;
        }

        /// <summary>Editor 专用：新增或覆盖指定 Key 的控件引用</summary>
        public void SetEntry(string key, UnityEngine.Object target)
        {
            // 1. 忽略空 Key 或空目标对象
            if (string.IsNullOrEmpty(key) || target == null) return;

            // 2. 若已存在同 Key 条目则覆盖更新并清空缓存
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].key == key)
                {
                    entries[i] = new ReferenceEntry { key = key, target = target };
                    _cache = null;
                    return;
                }
            }

            // 3. 若不存在则追加新条目并清空缓存
            entries.Add(new ReferenceEntry { key = key, target = target });
            _cache = null;
        }
#endif
    }
}
