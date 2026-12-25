using System;
using System.Collections.Generic;
using System.Reflection;
using HybridCLR;
using SimpleRustActor.AOT.Constant;
using UnityEngine;

namespace SimpleRustActor.AOT.HotUpdate
{
    /*
     功能：统一的热更 DLL、AOT 补充元数据与可热更配置 JSON 加载器。
     */
    public sealed class HotUpdateLoader
    {
        private static HotUpdateLoader _current;

        public static HotUpdateLoader Current
        {
            get
            {
                if (_current == null)
                {
                    _current = new HotUpdateLoader(new StreamingAssetsHotUpdateProvider());
                }
                return _current;
            }
        }

        private readonly IHotUpdateAssetProvider _provider;
        private bool _aotMetadataLoaded;

        /// <summary>使用指定资产提供者构造热更加载器，未指定时回退为 StreamingAssets 提供者</summary>
        public HotUpdateLoader(IHotUpdateAssetProvider provider)
        {
            // 1. 绑定热更资产提供者并在为空时使用默认本地实现
            _provider = provider ?? new StreamingAssetsHotUpdateProvider();
        }

        /// <summary>替换自定义热更资产提供者（如未来接入远端 HTTP 热更下载器）</summary>
        public static void ConfigureProvider(IHotUpdateAssetProvider provider)
        {
            // 1. 以新提供者重建全局默认 HotUpdateLoader 实例
            _current = new HotUpdateLoader(provider);
        }

        /// <summary>读取 Luban 导出的 JSON 配置文本（不含扩展名，自动拼接 Config/Json/{name}.json）</summary>
        public string ReadConfigJson(string tableFileName)
        {
            // 1. 自动补齐 .json 后缀并拼装相对路径
            string file = tableFileName.EndsWith(HotUpdateConst.JsonExtension, StringComparison.OrdinalIgnoreCase)
                ? tableFileName
                : tableFileName + HotUpdateConst.JsonExtension;
            string relativePath = $"{HotUpdateConst.ConfigJsonDir}/{file}";

            // 2. 通过资产提供者读取 UTF-8 配置文本
            return _provider.ReadAllText(relativePath);
        }

        /// <summary>校验编译产出的 HotUpdate.dll.bytes 是否存在且具备有效 PE 头（MZ）</summary>
        public bool VerifyCompiledHotUpdateDll(out int byteLength, out string error)
        {
            // 1. 初始化输出参数并校验热更 DLL 文件是否存在
            byteLength = 0;
            error = null;
            string relativePath = $"{HotUpdateConst.HotUpdateDllDir}/{HotUpdateConst.HotUpdateDllFileName}";
            if (!_provider.Exists(relativePath))
            {
                error = $"未找到热更程序集产物: {relativePath}";
                return false;
            }

            // 2. 读取字节流并校验长度与 PE 魔数头（MZ）
            byte[] bytes = _provider.ReadAllBytes(relativePath);
            byteLength = bytes.Length;
            if (bytes.Length < 2 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
            {
                error = $"热更 DLL PE 文件头无效: {relativePath} (size={bytes.Length})";
                return false;
            }
            return true;
        }

        /// <summary>在 IL2CPP 环境下为泛型共享加载 AOT 补充元数据</summary>
        public int LoadAotSupplementalMetadata()
        {
            // 1. 幂等检查，避免重复加载 AOT 补充元数据
            if (_aotMetadataLoaded) return 0;
            _aotMetadataLoaded = true;

            // 2. 编辑器环境跳过加载，真机 IL2CPP 环境逐个读取并注册补充元数据
#if UNITY_EDITOR
            return 0;
#else
            int loadedCount = 0;
            var uniqueDlls = new HashSet<string>(HotUpdateConst.DefaultAotMetadataAssemblies, StringComparer.OrdinalIgnoreCase);

            foreach (string dllName in uniqueDlls)
            {
                string bytesFileName = dllName.EndsWith(HotUpdateConst.DllBytesExtension, StringComparison.OrdinalIgnoreCase)
                    ? dllName
                    : (dllName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                        ? dllName + ".bytes"
                        : dllName + HotUpdateConst.DllBytesExtension);
                string relativePath = $"{HotUpdateConst.AotMetadataSubDir}/{bytesFileName}";
                if (!_provider.Exists(relativePath))
                {
                    continue;
                }

                byte[] dllBytes = _provider.ReadAllBytes(relativePath);
                LoadImageErrorCode err = RuntimeApi.LoadMetadataForAOTAssembly(dllBytes, HomologousImageMode.SuperSet);
                if (err != LoadImageErrorCode.OK)
                {
                    Debug.LogError($"[HotUpdateLoader] 加载 AOT 补充元数据失败: {dllName}, err={err}");
                }
                else
                {
                    loadedCount++;
                }
            }

            Debug.Log($"[HotUpdateLoader] AOT 补充元数据加载完成，共加载 {loadedCount} 个程序集");
            return loadedCount;
#endif
        }

        /// <summary>加载 HotUpdate 程序集（Editor 直跑源码或可选校验产物；Standalone/IL2CPP 从字节流 Assembly.Load）</summary>
        public Assembly LoadHotUpdateAssembly(bool verifyCompiledDllInEditor)
        {
            // 1. Editor 模式下按需校验 DLL 产物后从当前 AppDomain 查找已加载的源码程序集
#if UNITY_EDITOR
            if (verifyCompiledDllInEditor)
            {
                if (!VerifyCompiledHotUpdateDll(out int size, out string err))
                {
                    Debug.LogWarning($"[HotUpdateLoader] Editor 校验热更 DLL 未通过（继续使用源码程序集运行）: {err}");
                }
                else
                {
                    Debug.Log($"[HotUpdateLoader] Editor 已校验热更产物 {HotUpdateConst.HotUpdateDllFileName} ({size} bytes)");
                }
            }

            Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (string.Equals(loaded[i].GetName().Name, HotUpdateConst.HotUpdateAssemblyName, StringComparison.Ordinal))
                {
                    return loaded[i];
                }
            }
            throw new InvalidOperationException($"[HotUpdateLoader] Editor 中未找到热更程序集: {HotUpdateConst.HotUpdateAssemblyName}");
#else
            // 2. Standalone/IL2CPP 模式下先补齐 AOT 元数据，再从字节流动态加载热更程序集
            LoadAotSupplementalMetadata();
            string relativePath = $"{HotUpdateConst.HotUpdateDllDir}/{HotUpdateConst.HotUpdateDllFileName}";
            byte[] dllBytes = _provider.ReadAllBytes(relativePath);
            Assembly hotUpdateAsm = Assembly.Load(dllBytes);
            Debug.Log($"[HotUpdateLoader] 已从字节流加载热更程序集: {hotUpdateAsm.FullName} ({dllBytes.Length} bytes)");
            return hotUpdateAsm;
#endif
        }
    }
}
