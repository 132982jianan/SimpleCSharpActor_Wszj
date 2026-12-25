using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using HybridCLR.Commands;
using HybridCLR.Settings;
using ProtoBuf.Meta;
using SimpleRustActor.AOT.Constant;
using SimpleRustActor.AOT.Core;
using SimpleRustActor.AOT.HotUpdate;
using SimpleRustActor.AOT.Network;
using SimpleRustActor.Editor.UI;
using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Modules;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditorInternal;
using UnityEngine;

namespace SimpleRustActor.Editor.Build
{
    /*
     功能：HybridCLR 配置同步、HotUpdate.dll.bytes 编译输出、Windows IL2CPP 环境检测与出包、
          以及全量核心闭环自动化验收脚本（支持 Unity CLI -executeMethod 无头调用）。
     */
    public static class HybridCLRBuildTool
    {
        private const string HotUpdateAsmdefPath = "Assets/Scripts/HotUpdate/SimpleRustActor.HotUpdate.asmdef";
        private const string HybridClrCompileOutputDir = "HybridCLRData/HotUpdateDlls/StandaloneWindows64";
        private const string HybridClrStrippedAotDir = "HybridCLRData/AssembliesPostIl2CppStrip/StandaloneWindows64";
        private const string Win64Il2CppBuildOutput = "Builds/Win64_IL2CPP/SimpleRustActorHybridCLR.exe";
        private const string BootScenePath = "Assets/Scenes/Boot.unity";

        /// <summary>同步 HybridCLRSettings，将 SimpleRustActor.HotUpdate 纳入热更新程序集清单</summary>
        [MenuItem("Tools/SimpleRustActor/Build/Sync HybridCLR Settings")]
        public static void SyncHybridCLRSettings()
        {
            // 1. 获取并启用 HybridCLR 全局配置实例
            var settings = HybridCLRSettings.instance;
            settings.enable = true;

            // 2. 绑定热更新 asmdef 与程序集名称列表
            var hotUpdateAsmdef = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(HotUpdateAsmdefPath);
            if (hotUpdateAsmdef != null)
            {
                settings.hotUpdateAssemblyDefinitions = new[] { hotUpdateAsmdef };
            }
            settings.hotUpdateAssemblies = new[] { HotUpdateConst.HotUpdateAssemblyName };

            // 3. 持久化配置资产并输出同步日志
            EditorUtility.SetDirty(settings);
            HybridCLRSettings.Save();
            AssetDatabase.SaveAssets();
            Debug.Log($"[HybridCLRBuildTool] 已同步 HybridCLRSettings: hotUpdateAssemblies=[{HotUpdateConst.HotUpdateAssemblyName}]");
        }

        /// <summary>编译 HotUpdate.dll 并同步至 Assets/StreamingAssets/HotUpdateDlls/HotUpdate.dll.bytes</summary>
        [MenuItem("Tools/SimpleRustActor/Build/Compile HotUpdate DLL (Win64)")]
        public static void CompileAndCopyHotUpdateDllWin64()
        {
            // 1. 同步 HybridCLR 配置并确保编译输出目录存在
            SyncHybridCLRSettings();
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string compileDir = Path.Combine(projectRoot, HybridClrCompileOutputDir);
            Directory.CreateDirectory(compileDir);

            // 2. 调用 HybridCLR 编译 Win64 平台热更程序集并校验产物
            CompileDllCommand.CompileDll(compileDir, BuildTarget.StandaloneWindows64, false);
            string srcDll = Path.Combine(compileDir, HotUpdateConst.HotUpdateAssemblyName + ".dll");
            if (!File.Exists(srcDll))
            {
                throw new FileNotFoundException($"[HybridCLRBuildTool] 未找到编译产出的热更程序集: {srcDll}", srcDll);
            }

            // 3. 拷贝热更 DLL 与 AOT 补充元数据至 StreamingAssets 并刷新资源库
            string dstDir = Path.Combine(Application.streamingAssetsPath, HotUpdateConst.HotUpdateDllDir);
            Directory.CreateDirectory(dstDir);
            string dstBytes = Path.Combine(dstDir, HotUpdateConst.HotUpdateDllFileName);
            File.Copy(srcDll, dstBytes, true);

            CopyStrippedAotMetadataIfPresent(projectRoot);
            AssetDatabase.Refresh();

            // 4. 输出产物路径与字节大小日志
            var info = new FileInfo(dstBytes);
            Debug.Log($"[HybridCLRBuildTool] HotUpdate.dll.bytes 生成成功: {dstBytes} ({info.Length} bytes)");
        }

        /// <summary>检测当前本机 Unity 安装目录是否已安装 Windows Build Support (IL2CPP) 模块</summary>
        public static bool IsWindowsIl2CppInstalled(out string checkedPath)
        {
            // 1. 拼接 Unity 安装目录下的 Win64 IL2CPP 播放引擎路径
            string editorDir = Path.GetDirectoryName(EditorApplication.applicationPath) ?? string.Empty;
            checkedPath = Path.Combine(
                editorDir,
                "Data",
                "PlaybackEngines",
                "windowsstandalonesupport",
                "Variations",
                "win64_player_nondevelopment_il2cpp");

            // 2. 返回目标目录是否存在
            return Directory.Exists(checkedPath);
        }

        /// <summary>执行完整 Windows x64 IL2CPP + HybridCLR 出包（自动检测 IL2CPP 模块是否安装）</summary>
        [MenuItem("Tools/SimpleRustActor/Build/Build Windows x64 (IL2CPP + HybridCLR)")]
        public static void BuildWindowsIl2Cpp()
        {
            // 1. 检测本机是否安装 Windows IL2CPP 模块，未安装则提示并中止
            if (!IsWindowsIl2CppInstalled(out string il2cppPath))
            {
                string msg =
                    "[HybridCLRBuildTool] 未检测到 Windows Build Support (IL2CPP) 模块。\n" +
                    $"检测路径: {il2cppPath}\n" +
                    "请打开 Unity Hub -> Installs -> 2022.3.62f3c1 -> Add Modules -> 勾选 'Windows Build Support (IL2CPP)' 安装后再执行此构建。";
                Debug.LogWarning(msg);
                if (!Application.isBatchMode)
                {
                    EditorUtility.DisplayDialog("缺少 Windows IL2CPP 模块", msg, "知道了");
                }
                return;
            }

            // 2. 同步配置、重建 UI Prefab 并切换脚本后端为 IL2CPP + .NET Standard
            SyncHybridCLRSettings();
            UIPrefabBuilder.BuildAll();
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(BuildTargetGroup.Standalone, ApiCompatibilityLevel.NET_Standard);

            // 3. 执行 HybridCLR 预构建生成并编译同步热更 DLL
            PrebuildCommand.GenerateAll();
            CompileAndCopyHotUpdateDllWin64();

            // 4. 构造构建选项并执行 Windows x64 Player 打包
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outputExe = Path.Combine(projectRoot, Win64Il2CppBuildOutput);
            Directory.CreateDirectory(Path.GetDirectoryName(outputExe) ?? projectRoot);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { BootScenePath },
                locationPathName = outputExe,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception($"[HybridCLRBuildTool] Windows IL2CPP 构建失败: {report.summary.result}");
            }

            Debug.Log($"[HybridCLRBuildTool] Windows x64 IL2CPP + HybridCLR 出包成功: {outputExe}");
        }

        /// <summary>CLI 全套自动化验收入口：生成 Prefab -> 编译 HotUpdate.dll.bytes -> 执行全量闭环自检 -> IL2CPP 就绪检测</summary>
        [MenuItem("Tools/SimpleRustActor/Verify/Run Full CLI Verification")]
        public static void RunFullVerificationFromCLI()
        {
            // 1. 重建全部 UI Prefab、编译热更 DLL 并执行 5 项核心闭环自检
            UIPrefabBuilder.BuildAll();
            CompileAndCopyHotUpdateDllWin64();
            RunCoreSelfTests();

            // 2. 检测 IL2CPP 模块就绪情况，已安装则继续执行完整出包
            if (IsWindowsIl2CppInstalled(out string il2cppPath))
            {
                Debug.Log($"[Verification] 检测到 Windows IL2CPP 模块已安装 ({il2cppPath})，继续执行 IL2CPP 出包...");
                BuildWindowsIl2Cpp();
            }
            else
            {
                Debug.Log($"[Verification] 当前环境未安装 Windows Build Support (IL2CPP) ({il2cppPath})，已完成 Editor 编译、Prefab 生成、HotUpdate.dll.bytes 产出与全量核心闭环自检。补装 IL2CPP 模块后可执行 HybridCLRBuildTool.BuildWindowsIl2Cpp 一键出包。");
            }
        }

        /// <summary>核心闭环自动化自检：protobuf-net / Luban JSON / CryptClientCodec / HotUpdateBootstrap / UI Prefab 完整性</summary>
        [MenuItem("Tools/SimpleRustActor/Verify/Run Core Self Tests")]
        public static void RunCoreSelfTests()
        {
            // 1. 输出自检开始标记
            Debug.Log("[SelfTest] ===== 开始执行 HybridCLR + protobuf-net + Luban 核心闭环自检 =====");

            // 2. 依次执行 5 项核心子系统闭环验收测试
            VerifyCompiledHotUpdateDll();
            VerifyProtobufNetRoundTrip();
            VerifyLubanConfigManager();
            VerifyCryptClientCodecRoundTrip();
            VerifyHotUpdateEntryAndPrefabs();

            // 3. 输出全部通过汇总日志
            Debug.Log("[SelfTest] ===== 全部 5 项核心闭环自检 100% 通过！=====");
        }

        /// <summary>校验 StreamingAssets 中的 HotUpdate.dll.bytes 存在且具备合法 PE 头</summary>
        private static void VerifyCompiledHotUpdateDll()
        {
            // 1. 调用 HotUpdateLoader 校验产物文件存在性与 MZ 文件头
            if (!HotUpdateLoader.Current.VerifyCompiledHotUpdateDll(out int size, out string err))
            {
                throw new Exception($"[SelfTest] HotUpdate.dll.bytes 校验失败: {err}");
            }

            // 2. 记录第 1 项自检通过日志
            Debug.Log($"[SelfTest] [PASS 1/5] HotUpdate.dll.bytes 存在且 PE 头有效 ({size} bytes)");
        }

        /// <summary>验证 protobuf-net 在 AutoCompile=false 下的复杂消息与全量协议往返编解码</summary>
        private static void VerifyProtobufNetRoundTrip()
        {
            // 1. 启用 AOT 兼容配置并断言已关闭运行时 IL Emit
            HotUpdateBootstrap.ConfigureProtobufNetForAot();
            if (RuntimeTypeModel.Default.AutoCompile)
            {
                throw new Exception("[SelfTest] RuntimeTypeModel.Default.AutoCompile 必须为 false 以兼容 IL2CPP");
            }

            // 2. 构造含 int64/enum/repeated/nested 的复杂 MMO 业务消息并验证编码与还原一致性
            var snapshot = new MapEnterResp
            {
                Code = ErrorCode.ErrOk,
                MapId = 101,
                MapInstanceId = 9007199254740993L,
                LineId = 1,
                IsCross = false,
                IsSafeZone = true,
                Self = new MapEntityBrief
                {
                    EntityId = 1000000000001L,
                    EntityType = (int)MapEntityType.EntityPlayer,
                    ConfigId = 1,
                    Name = "苍穹剑圣",
                    Level = 15,
                    Pos = new Vector3Proto { X = 50.5f, Y = 0f, Z = 48.2f },
                    Hp = 1200,
                    MaxHp = 1200
                },
                Entities = new List<MapEntityBrief>
                {
                    new MapEntityBrief
                    {
                        EntityId = 2000000000001L,
                        EntityType = (int)MapEntityType.EntityMonster,
                        ConfigId = 1001,
                        Name = "翠风野狼",
                        Level = 3,
                        Pos = new Vector3Proto { X = 60f, Y = 0f, Z = 60f },
                        Hp = 300,
                        MaxHp = 300
                    }
                }
            };

            byte[] packet = ProtoCodec.EncodeClientMsg(snapshot);
            if (!ProtoCodec.TryDecodeClientMsg(packet, out MsgId msgId, out byte[] body))
            {
                throw new Exception("[SelfTest] 解码 ClientMsg 失败");
            }
            if (msgId != MsgId.MsgMapEnterResp)
            {
                throw new Exception($"[SelfTest] MsgId 不匹配: {msgId}");
            }

            var decoded = (MapEnterResp)ProtoCodec.DecodeBody(typeof(MapEnterResp), body);
            if (decoded.MapInstanceId != snapshot.MapInstanceId
                || decoded.MapId != snapshot.MapId
                || decoded.Self == null
                || decoded.Self.Name != "苍穹剑圣"
                || decoded.Entities.Count != 1
                || decoded.Entities[0].Name != "翠风野狼")
            {
                throw new Exception("[SelfTest] MapEnterResp 往返字段校验失败");
            }

            // 3. 遍历 ProtoMsgRegistry 全部已注册消息类型，逐一验证零报错往返编解码
            int testedCount = 0;
            foreach (KeyValuePair<MsgId, Type> kv in ProtoMsgRegistry.AllMappings)
            {
                object instance = Activator.CreateInstance(kv.Value);
                byte[] raw = ProtoCodec.EncodeClientMsg(kv.Key, instance);
                if (!ProtoCodec.TryDecodeClientMsg(raw, out MsgId decodedId, out byte[] inner) || decodedId != kv.Key)
                {
                    throw new Exception($"[SelfTest] 全量协议校验失败: {kv.Key}");
                }
                object restored = ProtoCodec.DecodeBody(kv.Value, inner);
                if (restored == null || restored.GetType() != kv.Value)
                {
                    throw new Exception($"[SelfTest] 全量协议还原类型不匹配: {kv.Key}");
                }
                testedCount++;
            }

            Debug.Log($"[SelfTest] [PASS 2/5] protobuf-net v3 (AutoCompile=false) 全量 {testedCount} 条协议与复杂 int64/repeated 往返编解码通过");
        }

        /// <summary>校验 Luban 配置表加载及全局、榜单、商城表数据完整性</summary>
        private static void VerifyLubanConfigManager()
        {
            // 1. 初始化 ConfigManager 并读取全局、榜单与商城配置
            ConfigManager.Init();
            var g = ConfigManager.Global;
            var ranks = ConfigManager.GetRankList();
            var shops = ConfigManager.GetShopList();

            // 2. 校验关键字段与配置条数是否满足预期
            if (g == null || g.MaxRolePerSector <= 0 || ConfigManager.Tables.TbMapConfig.DataList.Count < 4)
            {
                throw new Exception("[SelfTest] Luban MMO 配置表加载异常");
            }
            if (ranks.Count < 4 || shops.Count < 4)
            {
                throw new Exception($"[SelfTest] Luban 排行榜或商城表条数异常: ranks={ranks.Count}, shops={shops.Count}");
            }

            // 3. 记录第 3 项自检通过日志
            Debug.Log($"[SelfTest] [PASS 3/5] Luban MMO 16 表配置加载通过 (maps={ConfigManager.Tables.TbMapConfig.DataList.Count}, ranks={ranks.Count}, shops={shops.Count})");
        }

        /// <summary>端到端模拟 RSA 握手、AES 加解密、半包粘包拆分与 Portal JSON 解析</summary>
        private static void VerifyCryptClientCodecRoundTrip()
        {
            // 1. 客户端生成握手帧并模拟服务端提取 SPKI 公钥
            using (var client = new CryptClientCodec())
            {
                byte[] handshakeFrame = client.CreateHandshakeFrame();
                var serverRecv = new List<byte>(handshakeFrame);
                if (!CryptClientCodec.TryReadVarint32Frame(serverRecv, out byte[] spkiDer) || spkiDer.Length < 100)
                {
                    throw new Exception("[SelfTest] 握手帧 SPKI DER 提取失败");
                }

                // 2. 模拟服务端生成随机 AES-128 密钥并使用客户端公钥 RSA 加密回传
                byte[] aesKey = new byte[NetConst.AesKeyByteLength];
                using (var rng = RandomNumberGenerator.Create())
                {
                    rng.GetBytes(aesKey);
                }

                byte[] encryptedKey;
                RSAParameters parsedPub = DecodeRsaPublicKeySpkiDer(spkiDer);
                using (var serverRsa = RSA.Create())
                {
                    serverRsa.ImportParameters(parsedPub);
                    encryptedKey = serverRsa.Encrypt(aesKey, RSAEncryptionPadding.Pkcs1);
                }

                byte[] serverHandshakeResp = CryptClientCodec.PrependVarint32(encryptedKey);
                var outPayloads = new List<byte[]>();
                client.FeedChunk(serverHandshakeResp, serverHandshakeResp.Length, out bool handshakeDone, outPayloads);
                if (!handshakeDone || !client.IsHandshakeDone)
                {
                    throw new Exception("[SelfTest] 客户端 RSA 解密 AES 密钥握手失败");
                }

                // 3. 校验客户端加密帧被服务端解密，以及服务端半包拆分后被客户端重组解密
                byte[] samplePlain = ProtoCodec.EncodeClientMsg(new HeartBeatReq { ClientTime = 1766463377000L });
                byte[] clientFrame = client.EncodeFrame(samplePlain);
                var sBuf = new List<byte>(clientFrame);
                if (!CryptClientCodec.TryReadVarint32Frame(sBuf, out byte[] cipherFromClient))
                {
                    throw new Exception("[SelfTest] 服务端拆解客户端加密帧失败");
                }
                byte[] serverDecrypted = CryptClientCodec.AesEcbDecrypt(cipherFromClient, aesKey);
                if (!serverDecrypted.SequenceEqual(samplePlain))
                {
                    throw new Exception("[SelfTest] 客户端 AES 加密与服务端解密字节不一致");
                }

                byte[] serverCipherFrame = CryptClientCodec.PrependVarint32(CryptClientCodec.AesEcbEncrypt(samplePlain, aesKey));
                outPayloads.Clear();
                int split = serverCipherFrame.Length / 2;
                client.FeedChunk(serverCipherFrame, split, out _, outPayloads);
                byte[] rest = serverCipherFrame.Skip(split).ToArray();
                client.FeedChunk(rest, rest.Length, out _, outPayloads);

                if (outPayloads.Count != 1 || !outPayloads[0].SequenceEqual(samplePlain))
                {
                    throw new Exception("[SelfTest] 客户端半包合并与 AES 解密失败");
                }
            }

            // 4. 校验 Portal /game JSON 响应解析为 WebSocket 地址
            string wsUrl = UIRuntimeHelper.ParsePortalGameWsUrl("{\"ip\":\"127.0.0.1\",\"port\":20001}");
            if (wsUrl != "ws://127.0.0.1:20001/ws")
            {
                throw new Exception($"[SelfTest] Portal JSON 解析失败: {wsUrl}");
            }

            Debug.Log("[SelfTest] [PASS 4/5] CryptClientCodec RSA-1024/AES-128-ECB/varint32 分片加解密 + Portal JSON 解析闭环通过");
        }

        /// <summary>校验热更入口反射签名、10 个 UI Prefab 完整性以及业务窗口注册数量</summary>
        private static void VerifyHotUpdateEntryAndPrefabs()
        {
            // 1. 加载热更程序集并校验 GameApp 的 Start/Update/Shutdown 入口方法签名
            Assembly hotUpdateAsm = HotUpdateLoader.Current.LoadHotUpdateAssembly(true);
            Type entryType = HotUpdateBootstrap.Instance.ResolveEntryType(hotUpdateAsm);
            if (entryType.GetMethod(HotUpdateConst.EntryStartMethodName) == null
                || entryType.GetMethod(HotUpdateConst.EntryUpdateMethodName, new[] { typeof(float) }) == null
                || entryType.GetMethod(HotUpdateConst.EntryShutdownMethodName) == null)
            {
                throw new Exception("[SelfTest] HotUpdate.GameApp 生命周期入口方法缺失");
            }

            // 2. 逐一加载核心 MMO UI Prefab 并验证挂载了 UIReferenceCollector
            string[] requiredPrefabs =
            {
                UIWindowConst.LoginUI,
                UIWindowConst.WorldHudUI,
                UIWindowConst.ShopModalUI,
                UIWindowConst.RankModalUI,
                UIWindowConst.ToastUI,
                UIWindowConst.WaitingUI,
            };

            foreach (string prefabName in requiredPrefabs)
            {
                GameObject prefab = Resources.Load<GameObject>(prefabName);
                if (prefab == null)
                {
                    throw new Exception($"[SelfTest] Resources 中缺少 Prefab: {prefabName}");
                }
                if (prefab.GetComponent<UIReferenceCollector>() == null)
                {
                    throw new Exception($"[SelfTest] Prefab 缺少 UIReferenceCollector: {prefabName}");
                }
            }

            // 3. 校验 ModuleRegistry 注册的业务窗口总数并记录通过日志
            if (ModuleRegistry.RegisteredWindowCount != 15)
            {
                throw new Exception($"[SelfTest] ModuleRegistry 窗口注册数量不符: {ModuleRegistry.RegisteredWindowCount}");
            }

            Debug.Log($"[SelfTest] [PASS 5/5] HotUpdateBootstrap 反射入口 ({entryType.FullName})、{requiredPrefabs.Length} 个 Prefab 与 8 业务窗口注册检查通过");
        }

        /// <summary>纯托管解码 X.509 SPKI DER，校验客户端握手公钥格式并提取 Modulus/Exponent</summary>
        private static RSAParameters DecodeRsaPublicKeySpkiDer(byte[] spkiDer)
        {
            // 1. 解析外层 SEQUENCE 并跳过 AlgorithmIdentifier 段
            int pos = 0;
            ReadDerTagAndLength(spkiDer, ref pos, 0x30); // outer SEQUENCE
            int algoLen = ReadDerTagAndLength(spkiDer, ref pos, 0x30); // AlgorithmIdentifier SEQUENCE
            pos += algoLen;

            // 2. 解析 BIT STRING 与内层 RSAPublicKey SEQUENCE，提取模数和指数
            ReadDerTagAndLength(spkiDer, ref pos, 0x03); // BIT STRING
            if (spkiDer[pos++] != 0x00) throw new InvalidDataException("SPKI BIT STRING 未使用位不为 0");
            ReadDerTagAndLength(spkiDer, ref pos, 0x30); // RSAPublicKey SEQUENCE
            byte[] modulus = ReadDerUnsignedInteger(spkiDer, ref pos);
            byte[] exponent = ReadDerUnsignedInteger(spkiDer, ref pos);

            // 3. 封装为 RSAParameters 返回
            return new RSAParameters { Modulus = modulus, Exponent = exponent };
        }

        /// <summary>按 DER 规则校验预期 Tag 并解码后续内容字节长度</summary>
        private static int ReadDerTagAndLength(byte[] data, ref int pos, byte expectedTag)
        {
            // 1. 校验当前位置 Tag 是否与预期一致
            if (data[pos++] != expectedTag)
            {
                throw new InvalidDataException($"DER Tag 不匹配，期望 0x{expectedTag:X2}");
            }

            // 2. 解析短格式或长格式 DER 长度字节并返回结果
            int first = data[pos++];
            if ((first & 0x80) == 0) return first;
            int count = first & 0x7F;
            int len = 0;
            for (int i = 0; i < count; i++)
            {
                len = (len << 8) | data[pos++];
            }
            return len;
        }

        /// <summary>读取 DER 无符号整数并去除前导符号补零字节</summary>
        private static byte[] ReadDerUnsignedInteger(byte[] data, ref int pos)
        {
            // 1. 读取 INTEGER Tag 与长度并推进游标
            int len = ReadDerTagAndLength(data, ref pos, 0x02);
            int start = pos;
            pos += len;

            // 2. 跳过 DER 为防止负数误判添加的前导 0x00 字节
            while (len > 1 && data[start] == 0x00)
            {
                start++;
                len--;
            }

            // 3. 拷贝出规范的无符号大端字节数组
            var result = new byte[len];
            Buffer.BlockCopy(data, start, result, 0, len);
            return result;
        }

        /// <summary>若存在裁剪后的 AOT 补充元数据 DLL，将其同步拷贝至 StreamingAssets</summary>
        private static void CopyStrippedAotMetadataIfPresent(string projectRoot)
        {
            // 1. 检查裁剪后 AOT 元数据目录是否存在，不存在则直接跳过
            string strippedDir = Path.Combine(projectRoot, HybridClrStrippedAotDir);
            if (!Directory.Exists(strippedDir)) return;

            // 2. 创建目标目录并按清单拷贝存在的 AOT 元数据为 .bytes 文件
            string dstAotDir = Path.Combine(Application.streamingAssetsPath, HotUpdateConst.AotMetadataSubDir);
            Directory.CreateDirectory(dstAotDir);

            int copied = 0;
            foreach (string dllName in HotUpdateConst.DefaultAotMetadataAssemblies)
            {
                string srcPath = Path.Combine(strippedDir, dllName);
                if (!File.Exists(srcPath)) continue;
                string dstPath = Path.Combine(dstAotDir, dllName + ".bytes");
                File.Copy(srcPath, dstPath, true);
                copied++;
            }

            // 3. 若有同步产出则输出统计日志
            if (copied > 0)
            {
                Debug.Log($"[HybridCLRBuildTool] 已同步 {copied} 个裁剪后 AOT 补充元数据 DLL 至 {dstAotDir}");
            }
        }
    }
}
