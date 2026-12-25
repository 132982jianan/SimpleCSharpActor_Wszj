using System;

namespace SimpleRustActor.AOT.Core
{
    /*
     功能：统一资源加载抽象接口（面向后续 YooAsset / Addressables 无缝替换）。
     */
    public interface IAssetLoader
    {
        T LoadAsset<T>(string assetPath) where T : UnityEngine.Object;
        void LoadAssetAsync<T>(string assetPath, Action<T> onLoaded) where T : UnityEngine.Object;
        UnityEngine.GameObject InstantiatePrefab(string prefabPath);
        void InstantiatePrefabAsync(string prefabPath, Action<UnityEngine.GameObject> onInstantiated);
    }
}
