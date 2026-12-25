using UnityEngine;

namespace SimpleRustActor.AOT.Core
{
    /*
     功能：常驻 DontDestroyOnLoad 的 MonoBehaviour 泛型单例基类。
     */
    public class MonoSingleton<T> : MonoBehaviour where T : MonoBehaviour
    {
        private static T _instance;
        private static bool _applicationQuitting;

        public static T Instance
        {
            get
            {
                if (_applicationQuitting) return null;

                if (_instance == null)
                {
                    _instance = FindObjectOfType<T>();
                    if (_instance == null)
                    {
                        var go = new GameObject(typeof(T).Name);
                        _instance = go.AddComponent<T>();
                        DontDestroyOnLoad(go);
                    }
                }
                return _instance;
            }
        }

        /// <summary>绑定唯一常驻单例实例，若检测到重复实例则自动销毁自身</summary>
        protected virtual void Awake()
        {
            // 1. 若尚未注册实例则绑定当前对象并标记为跨场景常驻
            if (_instance == null)
            {
                _instance = this as T;
                DontDestroyOnLoad(gameObject);
            }
            // 2. 若已存在其他单例实例则销毁当前冗余对象
            else if (_instance != this)
            {
                Destroy(gameObject);
            }
        }

        /// <summary>应用退出时标记退出态，防止退出期访问单例时误重建对象</summary>
        protected virtual void OnApplicationQuit()
        {
            // 1. 置位应用退出标记以拦截后续懒加载创建
            _applicationQuitting = true;
        }
    }
}
