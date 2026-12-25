using SimpleRustActor.AOT;
using SimpleRustActor.HotUpdate.AutoFight;
using SimpleRustActor.HotUpdate.CombatFx;
using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Scene3D;
using UnityEngine;

namespace SimpleRustActor.HotUpdate
{
    /*
     功能：Unity HybridCLR 3D Action MMORPG 热更新层唯一启动类（由 AOT HotUpdateBootstrap 反射拉起）。
     */
    public sealed class GameApp
    {
        private bool _started;

        public void Start()
        {
            if (_started)
            {
                return;
            }
            _started = true;

            ConfigManager.Init();
            NetClient.Init();

            GameObject uiRoot = Main.UIRoot;
            UIManager.Init(uiRoot);
            ToastManager.Init(uiRoot);
            WaitingManager.Init(uiRoot);

            ModuleRegistry.InitAll();
            ModuleRegistry.StartEntry();

            Debug.Log("[GameApp] 3D Action MMORPG Unity HybridCLR + protobuf-net + Luban 客户端启动完成");
        }

        public void Update(float deltaTime)
        {
            if (!_started)
            {
                return;
            }
            NetClient.Tick(deltaTime);
            ModuleRegistry.TickAll(deltaTime);
            ToastManager.Tick(deltaTime);
            UIManager.Tick(deltaTime);
        }

        public void Shutdown()
        {
            if (!_started)
            {
                return;
            }
            _started = false;

            AutoFightController.Stop();
            CombatFxManager.ClearAll();
            MmoSceneManager.UnloadScene();
            EntityPool.ClearAll();

            UIManager.HideAllWindow();
            ToastManager.Clear();
            WaitingManager.Destroy();
            EventBus.ClearAll();
            NetClient.Disconnect();
        }
    }
}
