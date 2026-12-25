using System;
using System.Reflection;
using ProtoBuf.Meta;
using SimpleRustActor.AOT.Constant;
using SimpleRustActor.AOT.Core;
using UnityEngine;

namespace SimpleRustActor.AOT.HotUpdate
{
    /*
     功能：HybridCLR 热更新引导器（位于 AOT 层），负责禁用 protobuf-net 运行时 IL Emit、
          加载 HotUpdate 程序集并通过反射拉起 GameApp 的 Start / Update / Shutdown 生命周期。
     */
    public sealed class HotUpdateBootstrap : Singleton<HotUpdateBootstrap>
    {
        private object _gameAppInstance;
        private Action _startDelegate;
        private Action<float> _updateDelegate;
        private Action _shutdownDelegate;
        private bool _started;

        public bool IsStarted => _started;
        public Assembly HotUpdateAssembly { get; private set; }

        /// <summary>全局初始化 protobuf-net IL2CPP 兼容选项（彻底禁用 Reflection.Emit）</summary>
        public static void ConfigureProtobufNetForAot()
        {
            // 1. 关闭 RuntimeTypeModel 自动 IL 编译以确保 IL2CPP 平台安全运行
            RuntimeTypeModel.Default.AutoCompile = false;
        }

        /// <summary>加载热更程序集并启动 HotUpdate.GameApp</summary>
        public void StartHotUpdate()
        {
            // 1. 防止重复启动并初始化 protobuf-net 的 AOT 兼容开关
            if (_started) return;

            ConfigureProtobufNetForAot();

            // 2. 加载热更新程序集并反射绑定 GameApp 生命周期委托
            bool verifyInEditor = false;
#if UNITY_EDITOR
            verifyInEditor = UnityEditor.EditorPrefs.GetBool(HotUpdateConst.EditorVerifyDllPrefKey, false);
#endif
            HotUpdateAssembly = HotUpdateLoader.Current.LoadHotUpdateAssembly(verifyInEditor);
            BindEntryDelegates(HotUpdateAssembly);

            // 3. 标记已启动并调用热更入口 Start 方法
            _started = true;
            _startDelegate?.Invoke();
        }

        /// <summary>每帧驱动 HotUpdate.GameApp.Update(dt)</summary>
        public void Tick(float deltaTime)
        {
            // 1. 仅在已启动状态下转发帧更新至热更层委托
            if (!_started) return;
            _updateDelegate?.Invoke(deltaTime);
        }

        /// <summary>应用退出时执行热更侧清理</summary>
        public void Shutdown()
        {
            // 1. 幂等校验并重置运行标记
            if (!_started) return;
            _started = false;

            // 2. 安全调用热更侧 Shutdown 并在 finally 中释放实例与委托引用
            try
            {
                _shutdownDelegate?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[HotUpdateBootstrap] Shutdown 异常: {ex}");
            }
            finally
            {
                _gameAppInstance = null;
                _startDelegate = null;
                _updateDelegate = null;
                _shutdownDelegate = null;
            }
        }

        /// <summary>反射定位 GameApp 入口并缓存强类型委托，避免每帧反射开销</summary>
        public Type ResolveEntryType(Assembly hotUpdateAssembly)
        {
            // 1. 校验热更程序集参数非空
            if (hotUpdateAssembly == null)
            {
                throw new ArgumentNullException(nameof(hotUpdateAssembly));
            }

            // 2. 按常量类名查找入口类型，缺失时抛出 TypeLoadException
            Type entryType = hotUpdateAssembly.GetType(HotUpdateConst.HotUpdateEntryTypeName, false);
            if (entryType == null)
            {
                throw new TypeLoadException($"[HotUpdateBootstrap] 未在热更程序集找到入口类: {HotUpdateConst.HotUpdateEntryTypeName}");
            }
            return entryType;
        }

        /// <summary>实例化热更入口类并将 Start/Update/Shutdown 绑定为强类型委托</summary>
        private void BindEntryDelegates(Assembly hotUpdateAssembly)
        {
            // 1. 解析入口类型并创建 GameApp 实例
            Type entryType = ResolveEntryType(hotUpdateAssembly);
            _gameAppInstance = Activator.CreateInstance(entryType);

            // 2. 反射查找三个生命周期方法并校验签名完整性
            MethodInfo startMethod = entryType.GetMethod(HotUpdateConst.EntryStartMethodName, BindingFlags.Public | BindingFlags.Instance);
            MethodInfo updateMethod = entryType.GetMethod(HotUpdateConst.EntryUpdateMethodName, BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(float) }, null);
            MethodInfo shutdownMethod = entryType.GetMethod(HotUpdateConst.EntryShutdownMethodName, BindingFlags.Public | BindingFlags.Instance);

            if (startMethod == null || updateMethod == null || shutdownMethod == null)
            {
                throw new MissingMethodException($"[HotUpdateBootstrap] 入口类 {HotUpdateConst.HotUpdateEntryTypeName} 缺少 Start/Update/Shutdown 方法");
            }

            // 3. 创建并缓存强类型委托以消除后续每帧反射开销
            _startDelegate = (Action)Delegate.CreateDelegate(typeof(Action), _gameAppInstance, startMethod);
            _updateDelegate = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), _gameAppInstance, updateMethod);
            _shutdownDelegate = (Action)Delegate.CreateDelegate(typeof(Action), _gameAppInstance, shutdownMethod);
        }
    }
}
