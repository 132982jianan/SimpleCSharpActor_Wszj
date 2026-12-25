using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.MmoSystems;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Gm
{
    /*
     功能：独立「GM 调试控制台」窗口（与正式玩法彻底隔离，实时从服务端拉取指令清单并支持自定义命令行执行）。
     */
    public sealed class GmModalUI : BaseUI
    {
        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;
        private InputField _cmdInput;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.GmModalUI));
            AddEventListener<string>(EventConst.GmOutputEvent, _ => RefreshView());
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "开发者 GM 调试台";
            MmoSystemsCtrl.RequestGmList();
            RefreshView();
        }

        private void RefreshView()
        {
            if (_subtitleText != null)
            {
                _subtitleText.text = string.IsNullOrEmpty(MmoSystemsCtrl.LastGmOutput)
                    ? "输入任意 GM 指令执行，或点击下方服务端下发目录快速回填"
                    : $"最近回显：{MmoSystemsCtrl.LastGmOutput}";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.ClearContainer(_actionBar);
            _cmdInput = MmoModalHelper.AddActionInput(_actionBar, "输入指令，如：加货币 3 5000 或 刷怪 1001", 490f);
            MmoModalHelper.AddActionButton(_actionBar, "发送指令", MmoModalHelper.ColBtnGold, () =>
            {
                string cmd = _cmdInput != null ? FormatUtil.Trim(_cmdInput.text) : string.Empty;
                if (!string.IsNullOrEmpty(cmd)) MmoSystemsCtrl.SendGm(cmd);
            }, 130f);

            MmoModalHelper.ClearContainer(_listContent);
            for (int index = 0; index < MmoSystemsCtrl.GmCatalog.Count; index++)
            {
                GmCommandDesc item = MmoSystemsCtrl.GmCatalog[index];
                string sample = item.Usage;
                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"[{item.Category}] {item.Command}  （示例：{item.Usage}）",
                    item.Desc,
                    "填入",
                    MmoModalHelper.ColBtnPrimary,
                    () => { if (_cmdInput != null) _cmdInput.text = sample; },
                    "运行示例",
                    MmoModalHelper.ColBtnSuccess,
                    () => MmoSystemsCtrl.SendGm(sample));
            }
        }
    }
}
