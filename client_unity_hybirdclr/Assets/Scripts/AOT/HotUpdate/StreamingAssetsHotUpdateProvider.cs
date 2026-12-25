using System.IO;
using System.Text;
using UnityEngine;

namespace SimpleRustActor.AOT.HotUpdate
{
    /*
     功能：基于 Application.streamingAssetsPath 的本地热更资产读取器（Windows / Editor 直接读取文件）。
     */
    public sealed class StreamingAssetsHotUpdateProvider : IHotUpdateAssetProvider
    {
        private readonly string _rootPath;

        /// <summary>初始化本地热更资产提供者，默认根目录为 Application.streamingAssetsPath</summary>
        public StreamingAssetsHotUpdateProvider(string customRootPath = null)
        {
            // 1. 记录自定义或默认的 StreamingAssets 根目录路径
            _rootPath = string.IsNullOrEmpty(customRootPath) ? Application.streamingAssetsPath : customRootPath;
        }

        /// <summary>检查指定相对路径的本地热更资产文件是否存在</summary>
        public bool Exists(string relativePath)
        {
            // 1. 解析完整磁盘路径并检查文件存在性
            string fullPath = ResolvePath(relativePath);
            return File.Exists(fullPath);
        }

        /// <summary>读取指定相对路径的二进制热更资产字节数组</summary>
        public byte[] ReadAllBytes(string relativePath)
        {
            // 1. 解析完整路径并校验文件是否存在
            string fullPath = ResolvePath(relativePath);
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException($"[HotUpdateProvider] 未找到热更二进制资产: {fullPath}", fullPath);
            }

            // 2. 读取并返回全部原始字节
            return File.ReadAllBytes(fullPath);
        }

        /// <summary>以 UTF-8 编码读取指定相对路径的文本热更资产</summary>
        public string ReadAllText(string relativePath)
        {
            // 1. 解析完整路径并校验文件是否存在
            string fullPath = ResolvePath(relativePath);
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException($"[HotUpdateProvider] 未找到热更文本资产: {fullPath}", fullPath);
            }

            // 2. 按 UTF-8 编码读取并返回完整文本内容
            return File.ReadAllText(fullPath, Encoding.UTF8);
        }

        /// <summary>规范化相对路径分隔符并与根目录拼装为绝对路径</summary>
        private string ResolvePath(string relativePath)
        {
            // 1. 统一路径分隔符、去除前导斜杠并与根目录拼接
            string normalized = (relativePath ?? string.Empty).Replace('\\', '/').TrimStart('/');
            return Path.Combine(_rootPath, normalized);
        }
    }
}
