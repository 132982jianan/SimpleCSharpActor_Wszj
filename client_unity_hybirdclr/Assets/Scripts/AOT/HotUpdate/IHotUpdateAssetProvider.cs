namespace SimpleRustActor.AOT.HotUpdate
{
    /*
     功能：热更字节流与可覆盖配置数据读取接口，默认由 StreamingAssetsHotUpdateProvider 实现，
          清晰预留未来接入 HTTP 远端版本校验与 persistentDataPath 优先覆盖的扩展点。
     */
    public interface IHotUpdateAssetProvider
    {
        /// <summary>检查指定相对路径的热更资产是否存在</summary>
        bool Exists(string relativePath);

        /// <summary>读取指定相对路径的原始字节数组（用于 HotUpdate.dll.bytes 与 AOT 补充元数据）</summary>
        byte[] ReadAllBytes(string relativePath);

        /// <summary>读取指定相对路径的 UTF-8 文本内容（用于 Luban JSON 配置表）</summary>
        string ReadAllText(string relativePath);
    }
}
