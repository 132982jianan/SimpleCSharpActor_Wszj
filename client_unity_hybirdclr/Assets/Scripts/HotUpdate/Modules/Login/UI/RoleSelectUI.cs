using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Login
{
    /*
     功能：MMO 4 职业选角与创角大厅视图（支持战士/法师/刺客/弓手切换、随机昵称、创建角色、删除角色与进入 3D 世界）。
     */
    public sealed class RoleSelectUI : BaseUI
    {
        private Text _sectorTitleText;
        private Transform _roleListContent;
        private GameObject _roleItemTemplate;
        private InputField _roleNameInput;
        private Button _randomNameButton;
        private Button _createRoleButton;
        private Button _backToLoginButton;
        private Text _profDescText;
        private Button _prof1Button;
        private Button _prof2Button;
        private Button _prof3Button;
        private Button _prof4Button;

        private int _selectedProfession = 1;

        public override void OnInit()
        {
            _sectorTitleText = GetText(UIRefKeyConst.RoleSectorTitleText);
            _roleListContent = GetTransform(UIRefKeyConst.RoleListContent);
            _roleItemTemplate = GetGameObject(UIRefKeyConst.RoleItemTemplate);
            _roleNameInput = GetInput(UIRefKeyConst.RoleNameInput);
            _randomNameButton = GetButton(UIRefKeyConst.RandomNameButton);
            _createRoleButton = GetButton(UIRefKeyConst.CreateRoleButton);
            _backToLoginButton = GetButton(UIRefKeyConst.BackToLoginButton);
            _profDescText = GetText(UIRefKeyConst.ProfDescText);
            _prof1Button = GetButton(UIRefKeyConst.Prof1Button);
            _prof2Button = GetButton(UIRefKeyConst.Prof2Button);
            _prof3Button = GetButton(UIRefKeyConst.Prof3Button);
            _prof4Button = GetButton(UIRefKeyConst.Prof4Button);

            AddClickListener(_prof1Button, () => SelectProfession(1));
            AddClickListener(_prof2Button, () => SelectProfession(2));
            AddClickListener(_prof3Button, () => SelectProfession(3));
            AddClickListener(_prof4Button, () => SelectProfession(4));
            AddClickListener(_randomNameButton, () => LoginApi.RoleRandomName(_selectedProfession));
            AddClickListener(_createRoleButton, OnClickCreateRole);
            AddClickListener(_backToLoginButton, LoginCtrl.Logout);

            AddEventListener(EventConst.RoleListUpdatedEvent, RefreshAll);
        }

        public override void OnShow(object args = null)
        {
            SimpleRustActor.HotUpdate.Scene3D.MmoSceneManager.LoadRolePreviewStage(_selectedProfession);
            RefreshAll();
            if (_roleNameInput != null && string.IsNullOrEmpty(_roleNameInput.text))
            {
                LoginApi.RoleRandomName(_selectedProfession);
            }
        }

        private void SelectProfession(int profession)
        {
            _selectedProfession = profession;
            SimpleRustActor.HotUpdate.Scene3D.MmoSceneManager.LoadRolePreviewStage(_selectedProfession);
            RefreshProfessionPanel();
        }

        private void OnClickCreateRole()
        {
            string roleName = _roleNameInput != null ? FormatUtil.Trim(_roleNameInput.text) : string.Empty;
            if (string.IsNullOrEmpty(roleName))
            {
                ToastManager.Show("请先输入角色昵称或点击随机昵称", ToastKindConst.Error);
                return;
            }
            LoginApi.RoleCreate(roleName, _selectedProfession);
        }

        private void RefreshAll()
        {
            if (_sectorTitleText != null)
            {
                SectorServerInfo serverInfo = LoginModel.GetSelectedServer();
                _sectorTitleText.text = $"选角大厅 · {LoginModel.SelectedSectorId}服 {serverInfo.Name}（账号：{LoginModel.LoginName}）";
            }
            if (_roleNameInput != null && !string.IsNullOrEmpty(LoginModel.LastRandomName))
            {
                _roleNameInput.text = LoginModel.LastRandomName;
                LoginModel.LastRandomName = string.Empty;
            }

            RefreshProfessionPanel();
            RefreshRoleList();
        }

        private void RefreshProfessionPanel()
        {
            HighlightProf(_prof1Button, _selectedProfession == 1);
            HighlightProf(_prof2Button, _selectedProfession == 2);
            HighlightProf(_prof3Button, _selectedProfession == 3);
            HighlightProf(_prof4Button, _selectedProfession == 4);

            if (_profDescText != null)
            {
                cfg.ProfessionConfig cfg = ConfigManager.GetProfession(_selectedProfession);
                if (cfg != null)
                {
                    _profDescText.text = $"【{cfg.Name}】生命 {cfg.BaseHp} | 法力 {cfg.BaseMp} | 物攻 {cfg.BaseAttack} | 魔攻 {cfg.BaseMagicAttack}\n护甲 {cfg.BaseArmorP} | 魔抗 {cfg.BaseArmorM} | 移速 {cfg.MoveSpeed} | 自带 {cfg.InitSkillIds.Count} 项职业技能";
                }
            }
        }

        private void RefreshRoleList()
        {
            if (_roleListContent == null || _roleItemTemplate == null) return;
            ClearDynamicChildren(_roleListContent, _roleItemTemplate.name);
            _roleItemTemplate.SetActive(false);

            for (int index = 0; index < LoginModel.Roles.Count; index++)
            {
                RoleBrief role = LoginModel.Roles[index];
                GameObject row = Object.Instantiate(_roleItemTemplate, _roleListContent, false);
                row.SetActive(true);

                Text label = row.transform.Find("RoleLabel")?.GetComponent<Text>();
                if (label != null)
                {
                    string profName = ConfigManager.GetProfession(role.Profession)?.Name ?? $"职业{role.Profession}";
                    label.text = $"{role.Name} · {profName} Lv.{role.Level}\n战力 {role.CombatPower}";
                }

                long capturedRoleId = role.RoleId;
                Button enterBtn = row.transform.Find("EnterBtn")?.GetComponent<Button>();
                Button delBtn = row.transform.Find("DeleteBtn")?.GetComponent<Button>();
                AddClickListener(enterBtn, () => LoginApi.PlayerLogin(capturedRoleId));
                AddClickListener(delBtn, () => LoginApi.RoleDelete(capturedRoleId));
            }
        }

        private static void HighlightProf(Button button, bool active)
        {
            if (button == null) return;
            Image image = button.GetComponent<Image>();
            if (image != null)
            {
                image.color = active ? new Color(0.94f, 0.65f, 0.14f, 1f) : new Color(0.20f, 0.25f, 0.36f, 0.95f);
            }
        }
    }
}
