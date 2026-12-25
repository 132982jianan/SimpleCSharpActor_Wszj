using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.MmoSystems;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.MailActivity
{
    /*
     功能：独立「邮箱」系统窗口（收件箱浏览、单封/一键领取附件、一键清理已领邮件）。
     */
    public sealed class MailModalUI : BaseUI
    {
        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.MailModalUI));
            AddEventListener(EventConst.MailUpdatedEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "个人邮箱";
            MmoSystemsCtrl.RequestMailList();
            RefreshView();
        }

        private void RefreshView()
        {
            if (_subtitleText != null)
            {
                _subtitleText.text = $"收件箱共有 {MmoSystemsCtrl.Mails.Count} 封邮件（含拍卖行成交与运营福利邮件）";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.AddActionButton(_actionBar, "一键领取全部", MmoModalHelper.ColBtnGold, () => NetClient.Send(new MailClaimReq { MailId = 0L }), 140f);
            MmoModalHelper.AddActionButton(_actionBar, "清理已领邮件", MmoModalHelper.ColBtnDanger, () => NetClient.Send(new MailDeleteReq { MailId = 0L }), 140f);
            MmoModalHelper.AddActionButton(_actionBar, "刷新邮箱", MmoModalHelper.ColBtnPrimary, () => MmoSystemsCtrl.RequestMailList(), 108f);

            MmoModalHelper.ClearContainer(_listContent);
            if (MmoSystemsCtrl.Mails.Count == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, "邮箱里暂时没有新邮件");
                return;
            }

            for (int index = 0; index < MmoSystemsCtrl.Mails.Count; index++)
            {
                MailEntry mail = MmoSystemsCtrl.Mails[index];
                long capturedId = mail.MailId;
                int attachCount = mail.Attachments != null ? mail.Attachments.Count : 0;
                string status = mail.Claimed ? "已领取" : (attachCount > 0 ? $"含 {attachCount} 项附件" : "无附件");
                if (!mail.Claimed && attachCount > 0)
                {
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"{mail.Title}（发件人：{mail.SenderName} · {status}）",
                        mail.Content,
                        "领取附件",
                        MmoModalHelper.ColBtnSuccess,
                        () => NetClient.Send(new MailClaimReq { MailId = capturedId }));
                }
                else
                {
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"{mail.Title}（发件人：{mail.SenderName} · {status}）",
                        mail.Content,
                        "删除",
                        MmoModalHelper.ColBtnDanger,
                        () => NetClient.Send(new MailDeleteReq { MailId = capturedId }));
                }
            }
        }
    }
}
