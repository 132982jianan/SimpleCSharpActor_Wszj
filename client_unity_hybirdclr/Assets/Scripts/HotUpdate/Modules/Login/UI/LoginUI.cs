using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Login
{
    /*
     功能：MMO 多区服登录入口视图。
     */
    public sealed class LoginUI : BaseUI
    {
        private InputField _accountInput;
        private InputField _portalInput;
        private Text _sectorStatusText;
        private Button _sector1Button;
        private Button _sector2Button;
        private Button _refreshServerButton;
        private Button _loginButton;
        private Text _loginButtonText;

        public override void OnInit()
        {
            _accountInput = GetInput(UIRefKeyConst.AccountInput);
            _portalInput = GetInput(UIRefKeyConst.PortalInput);
            _sectorStatusText = GetText(UIRefKeyConst.SectorStatusText);
            _sector1Button = GetButton(UIRefKeyConst.Sector1Button);
            _sector2Button = GetButton(UIRefKeyConst.Sector2Button);
            _refreshServerButton = GetButton(UIRefKeyConst.RefreshServerButton);
            _loginButton = GetButton(UIRefKeyConst.LoginButton);
            _loginButtonText = GetText(UIRefKeyConst.LoginButtonText);

            AddClickListener(_sector1Button, () => SelectSector(1));
            AddClickListener(_sector2Button, () => SelectSector(2));
            AddClickListener(_refreshServerButton, OnClickRefreshServers);
            AddClickListener(_loginButton, OnClickLogin);
            AddEventListener(EventConst.LoginStateChangedEvent, RefreshState);
        }

        public override void OnShow(object args = null)
        {
            SimpleRustActor.HotUpdate.Scene3D.MmoSceneManager.UnloadPreviewStage();
            SimpleRustActor.HotUpdate.Scene3D.MmoSceneManager.UnloadScene();
            if (_accountInput != null)
            {
                _accountInput.text = LoginModel.LoginName;
            }
            if (_portalInput != null)
            {
                _portalInput.text = LoginModel.PortalUrl;
            }
            RefreshState();
            LoginCtrl.RefreshServers(LoginModel.PortalUrl);
        }

        private void SelectSector(int sectorId)
        {
            LoginModel.SelectedSectorId = sectorId;
            RefreshState();
        }

        private void OnClickRefreshServers()
        {
            string portalUrl = _portalInput != null ? _portalInput.text : LoginModel.PortalUrl;
            LoginCtrl.RefreshServers(portalUrl);
        }

        private void OnClickLogin()
        {
            string accountName = _accountInput != null ? _accountInput.text : string.Empty;
            string portalUrl = _portalInput != null ? _portalInput.text : string.Empty;
            LoginCtrl.Login(accountName, portalUrl);
        }

        private void RefreshState()
        {
            SectorServerInfo selected = LoginModel.GetSelectedServer();
            if (_sectorStatusText != null)
            {
                _sectorStatusText.text = $"当前选择：{selected.SectorId}服 {selected.Name} ({selected.WsUrl})";
            }
            SetButtonHighlight(_sector1Button, LoginModel.SelectedSectorId == 1);
            SetButtonHighlight(_sector2Button, LoginModel.SelectedSectorId == 2);

            if (_loginButton != null)
            {
                _loginButton.interactable = !LoginModel.Loading;
            }
            if (_loginButtonText != null)
            {
                _loginButtonText.text = LoginModel.Loading ? "正在握手连接..." : $"连接 {selected.Name} · 进入选角";
            }
        }

        private static void SetButtonHighlight(Button button, bool active)
        {
            if (button == null) return;
            Image image = button.GetComponent<Image>();
            if (image != null)
            {
                image.color = active ? new Color(0.16f, 0.50f, 0.88f, 1f) : new Color(0.20f, 0.25f, 0.36f, 0.95f);
            }
        }
    }
}
