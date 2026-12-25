namespace SimpleRustActor.AOT.Constant
{
    /*
     功能：HybridCLR 热更新路径、程序集名、反射入口与补充元数据清单常量总表（单源唯一真相，消除硬编码）。
     */
    public static class HotUpdateConst
    {
        public const string HotUpdateAssemblyName = "SimpleRustActor.HotUpdate";
        public const string HotUpdateEntryTypeName = "SimpleRustActor.HotUpdate.GameApp";
        public const string EntryStartMethodName = "Start";
        public const string EntryUpdateMethodName = "Update";
        public const string EntryShutdownMethodName = "Shutdown";

        public const string HotUpdateDllDir = "HotUpdateDlls";
        public const string AotMetadataSubDir = "HotUpdateDlls/AOT";
        public const string ConfigJsonDir = "Config/Json";

        public const string HotUpdateDllFileName = "HotUpdate.dll.bytes";
        public const string DllBytesExtension = ".dll.bytes";
        public const string JsonExtension = ".json";

        public const string EditorVerifyDllPrefKey = "SimpleRustActor.HybridCLR.VerifyCompiledDllOnPlay";

        /// <summary>默认需要加载的 AOT 补充元数据程序集清单（与 AOTGenericReferences 合并去重）</summary>
        public static readonly string[] DefaultAotMetadataAssemblies =
        {
            "mscorlib.dll",
            "System.dll",
            "System.Core.dll",
            "Newtonsoft.Json.dll",
            "protobuf-net.dll",
            "protobuf-net.Core.dll",
            "System.Collections.Immutable.dll",
            "System.Runtime.CompilerServices.Unsafe.dll",
            "SimpleRustActor.AOT.dll",
        };
    }
}
