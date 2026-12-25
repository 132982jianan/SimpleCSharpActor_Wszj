using System;
using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Shop
{
    /*
     功能：独立「多页签商城」系统窗口（全部 / 常规商店 / 每日限购 / 荣誉商店 / 公会商店，已领/售罄商品自动置灰禁用）。
     */
    public sealed class ShopModalUI : BaseUI
    {
        private static readonly Color ColBtnDisabled = new Color(0.22f, 0.25f, 0.33f, 0.85f);

        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;
        private int _activeTabType;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.ShopModalUI));
            AddEventListener(EventConst.ShopUpdatedEvent, RefreshList);
            AddEventListener(EventConst.PlayerUpdatedEvent, RefreshList);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "多页签商城";
            RefreshList();
        }

        private void RefreshList()
        {
            if (_subtitleText != null)
            {
                _subtitleText.text = $"金币 {FormatUtil.FormatNumber(PlayerModel.GetCurrency(CurrencyType.CurrencyGold))} | 绑钻 {FormatUtil.FormatNumber(PlayerModel.GetCurrency(CurrencyType.CurrencyBindDiamond))} | 钻石 {FormatUtil.FormatNumber(PlayerModel.GetCurrency(CurrencyType.CurrencyDiamond))} | 荣誉 {PlayerModel.GetCurrency(CurrencyType.CurrencyHonor)}";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.AddTabButton(_tabBar, "全部商品", _activeTabType == 0, () => { _activeTabType = 0; RefreshList(); });
            MmoModalHelper.AddTabButton(_tabBar, "常规商店", _activeTabType == 1, () => { _activeTabType = 1; RefreshList(); });
            MmoModalHelper.AddTabButton(_tabBar, "每日限购", _activeTabType == 2, () => { _activeTabType = 2; RefreshList(); });
            MmoModalHelper.AddTabButton(_tabBar, "荣誉商店", _activeTabType == 3, () => { _activeTabType = 3; RefreshList(); });
            MmoModalHelper.AddTabButton(_tabBar, "公会商店", _activeTabType == 4, () => { _activeTabType = 4; RefreshList(); });

            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.ClearContainer(_listContent);

            for (int index = 0; index < ShopModel.Items.Count; index++)
            {
                ShopItemView itemView = ShopModel.Items[index];
                if (_activeTabType > 0 && itemView.TabType != _activeTabType) continue;

                cfg.ItemConfig itemCfg = ConfigManager.GetItem(itemView.ItemId);
                string itemName = itemCfg != null ? itemCfg.Name : $"道具#{itemView.ItemId}";
                string currencyName = ResolveCurrencyName(itemView.CurrencyType);
                string limitText = itemView.DailyLimit > 0 ? $"今日限购 {itemView.BoughtToday}/{itemView.DailyLimit}" : "不限购";
                bool soldOut = itemView.DailyLimit > 0 && itemView.BoughtToday >= itemView.DailyLimit;
                bool isFree = itemView.Price == 0;
                int capturedId = itemView.ShopItemId;

                string btnLabel = soldOut
                    ? (isFree ? "今日已领" : "今日已售罄")
                    : (isFree ? "免费领取" : "购买");
                Color btnColor = soldOut
                    ? ColBtnDisabled
                    : (isFree ? MmoModalHelper.ColBtnSuccess : MmoModalHelper.ColBtnGold);
                Action btnAction = soldOut ? null : (Action)(() => ShopApi.Buy(capturedId, 1));

                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"{itemName} x{itemView.ItemCount}",
                    $"单价：{(isFree ? "每日免费" : $"{itemView.Price} {currencyName}")} | {limitText}",
                    btnLabel,
                    btnColor,
                    btnAction);
            }
        }

        private static string ResolveCurrencyName(int currencyType)
        {
            switch ((CurrencyType)currencyType)
            {
                case CurrencyType.CurrencyGold: return "金币";
                case CurrencyType.CurrencyBindDiamond: return "绑钻";
                case CurrencyType.CurrencyDiamond: return "钻石";
                case CurrencyType.CurrencyHonor: return "荣誉点";
                case CurrencyType.CurrencyGuildContrib: return "公会贡献";
                default: return "货币";
            }
        }
    }
}
