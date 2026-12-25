using System.Collections.Generic;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.Scene3D
{
    /*
     功能：3D 场景实体与特效对象池，避免九宫格 AOI 频繁进出视野造成的 Instantiate/Destroy GC 抖动。
     */
    public static class EntityPool
    {
        private static readonly Dictionary<string, Stack<GameObject>> PoolMap = new Dictionary<string, Stack<GameObject>>();
        private static Transform _poolRoot;

        public static void Init()
        {
            if (_poolRoot == null)
            {
                GameObject rootObj = new GameObject("[MmoEntityPool]");
                UnityEngine.Object.DontDestroyOnLoad(rootObj);
                _poolRoot = rootObj.transform;
            }
        }

        public static GameObject Acquire(string poolKey, PrimitiveType primitiveType, Color color, Vector3 scale)
        {
            Init();
            if (PoolMap.TryGetValue(poolKey, out Stack<GameObject> bucket) && bucket.Count > 0)
            {
                GameObject cached = bucket.Pop();
                if (cached != null)
                {
                    cached.SetActive(true);
                    return cached;
                }
            }

            GameObject created = GameObject.CreatePrimitive(primitiveType);
            created.name = poolKey;
            created.transform.localScale = scale;
            Renderer renderer = created.GetComponent<Renderer>();
            if (renderer != null && renderer.material != null)
            {
                renderer.material.color = color;
            }
            return created;
        }

        public static void Release(string poolKey, GameObject instance)
        {
            if (instance == null)
            {
                return;
            }
            Init();
            instance.SetActive(false);
            instance.transform.SetParent(_poolRoot, false);
            if (!PoolMap.TryGetValue(poolKey, out Stack<GameObject> bucket))
            {
                bucket = new Stack<GameObject>();
                PoolMap[poolKey] = bucket;
            }
            bucket.Push(instance);
        }

        public static void ClearAll()
        {
            foreach (KeyValuePair<string, Stack<GameObject>> pair in PoolMap)
            {
                while (pair.Value.Count > 0)
                {
                    GameObject item = pair.Value.Pop();
                    if (item != null)
                    {
                        UnityEngine.Object.Destroy(item);
                    }
                }
            }
            PoolMap.Clear();
        }
    }
}
