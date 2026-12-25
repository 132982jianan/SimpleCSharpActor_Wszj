using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using SimpleRustActor.AOT.Constant;
using SimpleRustActor.AOT.Network;
using SimpleRustActor.HotUpdate.AutoFight;
using SimpleRustActor.HotUpdate.CombatFx;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.Clock;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Modules.World;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using SimpleRustActor.HotUpdate.RedPoint;
using SimpleRustActor.HotUpdate.Scene3D;

namespace SimpleRustActor.HotUpdate.Modules.Login
{
    /*
     功能：MMO 多区服选服、4 职业选角/创角与单 MongoDB 极简直连跨服（CrossTransferPush）控制器。
     */
    public static class LoginCtrl
    {
        public static void Init()
        {
            LoginModel.Init();

            EventBus.On<string>(EventConst.NetDisconnectedEvent, OnEventNetDisconnected);

            NetClient.AddMsgListener<AccountLoginResp>(OnMsgAccountLoginResp);
            NetClient.AddMsgListener<RoleListResp>(OnMsgRoleListResp);
            NetClient.AddMsgListener<RoleRandomNameResp>(OnMsgRoleRandomNameResp);
            NetClient.AddMsgListener<RoleCreateResp>(OnMsgRoleCreateResp);
            NetClient.AddMsgListener<RoleDeleteResp>(OnMsgRoleDeleteResp);
            NetClient.AddMsgListener<ReturnToSelectRoleResp>(OnMsgReturnToSelectRoleResp);
            NetClient.AddMsgListener<PlayerLoginResp>(OnMsgPlayerLoginResp);
            NetClient.AddMsgListener<TransferLoginResp>(OnMsgTransferLoginResp);
            NetClient.AddMsgListener<PlayerLoginFinishPush>(OnMsgPlayerLoginFinishPush);
            NetClient.AddMsgListener<CrossTransferPush>(OnMsgCrossTransferPush);
            NetClient.AddMsgListener<AccountFailPush>(OnMsgAccountFailPush);
            NetClient.AddMsgListener<AccountLogoutPush>(OnMsgAccountLogoutPush);
        }

        public static void FinishLoading()
        {
            LoginModel.Loading = false;
            WaitingManager.Hide();
            EventBus.Emit(EventConst.LoginStateChangedEvent);
        }

        public static void SwitchScreen(ScreenConst target)
        {
            LoginModel.Screen = target;
            UIManager.HideAllWindow();

            switch (target)
            {
                case ScreenConst.Login:
                    AutoFightController.Stop();
                    CombatFxManager.ClearAll();
                    MmoSceneManager.UnloadScene();
                    UIManager.ShowWindow(UIWindowConst.LoginUI);
                    break;
                case ScreenConst.RoleSelect:
                    AutoFightController.Stop();
                    CombatFxManager.ClearAll();
                    MmoSceneManager.UnloadScene();
                    UIManager.ShowWindow(UIWindowConst.RoleSelectUI);
                    break;
                case ScreenConst.World:
                    UIManager.ShowWindow(UIWindowConst.WorldHudUI);
                    break;
            }
        }

        public static void RefreshServers(string customPortal)
        {
            string portal = FormatUtil.Trim(customPortal);
            if (string.IsNullOrEmpty(portal))
            {
                portal = NetConst.DefaultPortalUrl;
            }
            portal = portal.TrimEnd('/');

            HttpManager.Instance.Get(
                portal + "/servers",
                json =>
                {
                    try
                    {
                        JObject root = JObject.Parse(json);
                        JArray array = root["servers"] as JArray;
                        if (array != null && array.Count > 0)
                        {
                            List<SectorServerInfo> parsed = new List<SectorServerInfo>();
                            for (int index = 0; index < array.Count; index++)
                            {
                                JObject item = array[index] as JObject;
                                if (item == null) continue;
                                int sectorId = item.Value<int?>("sectorId") ?? (index + 1);
                                string name = item.Value<string>("name") ?? $"第{sectorId}服";
                                string wsUrl = item.Value<string>("wsUrl") ?? $"ws://127.0.0.1:{20099 + sectorId}/ws";
                                parsed.Add(new SectorServerInfo { SectorId = sectorId, Name = name, WsUrl = wsUrl });
                            }
                            LoginModel.SetServers(parsed);
                            ToastManager.Show($"已刷新区服列表（共 {parsed.Count} 个正常服在线）", ToastKindConst.Ok);
                            EventBus.Emit(EventConst.LoginStateChangedEvent);
                        }
                    }
                    catch (Exception exception)
                    {
                        ToastManager.Show($"解析区服列表失败: {exception.Message}", ToastKindConst.Error);
                    }
                },
                errMsg => ToastManager.Show(string.IsNullOrEmpty(errMsg) ? "连接 Portal /servers 失败" : errMsg, ToastKindConst.Error));
        }

        public static void Login(string name, string customPortal)
        {
            string trimmed = FormatUtil.Trim(name);
            if (string.IsNullOrEmpty(trimmed))
            {
                ToastManager.Show("请输入冒险者账号名", ToastKindConst.Error);
                return;
            }

            string portal = FormatUtil.Trim(customPortal);
            if (string.IsNullOrEmpty(portal))
            {
                portal = NetConst.DefaultPortalUrl;
            }
            portal = portal.TrimEnd('/');
            LoginModel.SaveCredentials(trimmed, portal);

            SectorServerInfo targetServer = LoginModel.GetSelectedServer();
            LoginModel.Loading = true;
            WaitingManager.Show($"正在连接 {targetServer.Name} 并完成加密握手...");
            EventBus.Emit(EventConst.LoginStateChangedEvent);

            NetClient.Connect(targetServer.WsUrl, () => LoginApi.AccountLogin(trimmed));
        }

        public static void Logout()
        {
            AutoFightController.Stop();
            RedPointTree.Clear();
            NetClient.Disconnect();
            EventBus.Emit(EventConst.SessionResetEvent);
            SwitchScreen(ScreenConst.Login);
        }

        private static void OnEventNetDisconnected(string reason)
        {
            FinishLoading();
            AutoFightController.Stop();
            RedPointTree.Clear();
            EventBus.Emit(EventConst.SessionResetEvent);
            if (LoginModel.Screen != ScreenConst.Login)
            {
                SwitchScreen(ScreenConst.Login);
            }
            ToastManager.Show($"连接已断开：{reason ?? string.Empty}", ToastKindConst.Error);
        }

        private static void OnMsgAccountLoginResp(AccountLoginResp resp)
        {
            FinishLoading();
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }

            LoginModel.AccountId = resp.AccountId;
            LoginModel.SelectedSectorId = resp.SectorId;
            LoginModel.SetRoles(resp.Roles);
            ClockCtrl.Sync(resp.ServerTime);
            SwitchScreen(ScreenConst.RoleSelect);
            EventBus.Emit(EventConst.RoleListUpdatedEvent);
        }

        private static void OnMsgRoleListResp(RoleListResp resp)
        {
            if (resp.Code == ErrorCode.ErrOk)
            {
                LoginModel.SetRoles(resp.Roles);
                EventBus.Emit(EventConst.RoleListUpdatedEvent);
            }
        }

        private static void OnMsgRoleRandomNameResp(RoleRandomNameResp resp)
        {
            if (resp.Code == ErrorCode.ErrOk && !string.IsNullOrEmpty(resp.Name))
            {
                LoginModel.LastRandomName = resp.Name;
                EventBus.Emit(EventConst.RoleListUpdatedEvent);
            }
        }

        private static void OnMsgRoleCreateResp(RoleCreateResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                FinishLoading();
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            ToastManager.Show($"角色「{resp.Role.Name}」创建成功，正在进入世界...", ToastKindConst.Ok);
            LoginApi.PlayerLogin(resp.Role.RoleId);
        }

        private static void OnMsgRoleDeleteResp(RoleDeleteResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            ToastManager.Show("角色已删除", ToastKindConst.Info);
            LoginApi.RoleList();
        }

        private static void OnMsgReturnToSelectRoleResp(ReturnToSelectRoleResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            LoginModel.SetRoles(resp.Roles);
            SwitchScreen(ScreenConst.RoleSelect);
            EventBus.Emit(EventConst.RoleListUpdatedEvent);
        }

        private static void OnMsgPlayerLoginResp(PlayerLoginResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                FinishLoading();
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            PlayerCtrl.UpdateDetail(resp.Role, resp.SectorId, resp.IsCrossServer);
            ClockCtrl.Sync(resp.ServerTime);
        }

        private static void OnMsgTransferLoginResp(TransferLoginResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                FinishLoading();
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                SwitchScreen(ScreenConst.Login);
                return;
            }
            PlayerCtrl.UpdateDetail(resp.Role, resp.SectorId, resp.IsCrossServer);
            ClockCtrl.Sync(resp.ServerTime);
        }

        private static void OnMsgPlayerLoginFinishPush(PlayerLoginFinishPush push)
        {
            FinishLoading();
            SwitchScreen(ScreenConst.World);
            WorldApi.EnterMap();
            ToastManager.Show(push.IsCrossServer ? "已零快照极简直连进入跨服场景！" : "欢迎进入 3D 动作武神世界！", ToastKindConst.Ok);
        }

        private static void OnMsgCrossTransferPush(CrossTransferPush push)
        {
            AutoFightController.Stop();
            WaitingManager.Show(push.IsCross ? "正在直连跨服场景..." : "正在返回本服主城...");
            EventBus.Emit(EventConst.CrossTransferStartedEvent, push);

            NetClient.TransferReconnect(push.TargetWsUrl, () =>
            {
                LoginApi.TransferLogin(push.TransferToken, push.RoleId);
            });
        }

        private static void OnMsgAccountFailPush(AccountFailPush push)
        {
            FinishLoading();
            string msg = !string.IsNullOrEmpty(push.Message) ? push.Message : ErrorText.Get(push.Code);
            ToastManager.Show(msg, ToastKindConst.Error);
            NetClient.Disconnect();
        }

        private static void OnMsgAccountLogoutPush(AccountLogoutPush push)
        {
            FinishLoading();
            AutoFightController.Stop();
            NetClient.Disconnect();
            EventBus.Emit(EventConst.SessionResetEvent);
            SwitchScreen(ScreenConst.Login);
            string msg = !string.IsNullOrEmpty(push.Message) ? push.Message : "账号已登出";
            ToastManager.Show(msg, ToastKindConst.Error);
        }
    }
}
