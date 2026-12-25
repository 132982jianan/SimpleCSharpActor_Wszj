using System;
using UnityEngine;

namespace SimpleRustActor.AOT.Core
{
    /*
     功能：基于 Unity Resources 的默认 IAssetLoader 实现，直接复用 ResourceLoader 字体兜底能力。
     */
    public sealed class ResourcesAssetLoader : IAssetLoader
    {
        public static IAssetLoader Current { get; set; } = new ResourcesAssetLoader();

        public T LoadAsset<T>(string assetPath) where T : UnityEngine.Object
        {
            return ResourceLoader.Instance != null
                ? ResourceLoader.Instance.Load<T>(assetPath)
                : Resources.Load<T>(assetPath);
        }

        public void LoadAssetAsync<T>(string assetPath, Action<T> onLoaded) where T : UnityEngine.Object
        {
            T loaded = LoadAsset<T>(assetPath);
            onLoaded?.Invoke(loaded);
        }

        public GameObject InstantiatePrefab(string prefabPath)
        {
            return ResourceLoader.Instance != null
                ? ResourceLoader.Instance.LoadAndInstantiate(prefabPath)
                : null;
        }

        public void InstantiatePrefabAsync(string prefabPath, Action<GameObject> onInstantiated)
        {
            if (ResourceLoader.Instance != null)
            {
                ResourceLoader.Instance.LoadAndInstantiateAsync(prefabPath, onInstantiated);
            }
            else
            {
                onInstantiated?.Invoke(null);
            }
        }
    }
}
