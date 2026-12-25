using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.MmoSystems;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Auction
{
    /*
     功能：独立「拍卖行」系统窗口（本区在售拍品浏览与一口价购买 / 我的寄售下架 / 从背包上架非绑定物品）。
     */
    public sealed class AuctionModalUI : BaseUI
    {
        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;
        private int _activeTab;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.AuctionModalUI));
            AddEventListener(EventConst.AuctionUpdatedEvent, RefreshView);
            AddEventListener(EventConst.BagUpdatedEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "拍卖行";
            MmoSystemsCtrl.RequestAuctionList();
            RefreshView();
        }

        private void RefreshView()
        {
            if (_subtitleText != null)
            {
                _subtitleText.text = $"钻石余额 {FormatUtil.FormatNumber(PlayerModel.GetCurrency(CurrencyType.CurrencyDiamond))} | 交易成交后货物与货款自动通过邮件发放";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.AddTabButton(_tabBar, "在售拍品", _activeTab == 0, () => { _activeTab = 0; MmoSystemsCtrl.RequestAuctionList(0, false); RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "我的寄售", _activeTab == 1, () => { _activeTab = 1; MmoSystemsCtrl.RequestAuctionList(0, true); RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "我要上架", _activeTab == 2, () => { _activeTab = 2; RefreshView(); });

            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.AddActionButton(_actionBar, "刷新拍品", MmoModalHelper.ColBtnPrimary, () => MmoSystemsCtrl.RequestAuctionList(0, _activeTab == 1), 116f);

            MmoModalHelper.ClearContainer(_listContent);
            if (_activeTab == 2)
            {
                RenderSellFromBag();
                return;
            }

            if (MmoSystemsCtrl.AuctionItems.Count == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, _activeTab == 1 ? "您当前没有寄售中的拍品" : "拍卖行暂无在售物品，可切至「我要上架」寄售非绑定物品");
                return;
            }

            long selfRoleId = PlayerModel.RoleId;
            for (int index = 0; index < MmoSystemsCtrl.AuctionItems.Count; index++)
            {
                AuctionItemEntry entry = MmoSystemsCtrl.AuctionItems[index];
                cfg.ItemConfig cfg = entry.Item != null ? ConfigManager.GetItem(entry.Item.ItemId) : null;
                string itemName = cfg != null ? cfg.Name : $"物品#{entry.Item?.ItemId}";
                long capturedId = entry.AuctionId;
                long buyoutPrice = entry.BuyoutPrice;

                if (entry.SellerRoleId == selfRoleId)
                {
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"{itemName} x{entry.Item?.Count ?? 1}（我的寄售）",
                        $"起拍 {entry.StartPrice} 钻 | 一口价 {entry.BuyoutPrice} 钻 | 当前最高价 {entry.CurrentBid} 钻",
                        "下架撤回",
                        MmoModalHelper.ColBtnDanger,
                        () => NetClient.Send(new AuctionCancelReq { AuctionId = capturedId }));
                }
                else
                {
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"{itemName} x{entry.Item?.Count ?? 1}（卖家：{entry.SellerName}）",
                        $"一口价 {entry.BuyoutPrice} 钻 | 当前竞价 {entry.CurrentBid} 钻",
                        $"直购({buyoutPrice}钻)",
                        MmoModalHelper.ColBtnGold,
                        () => NetClient.Send(new AuctionBidOrBuyReq { AuctionId = capturedId, Buyout = true, BidPrice = buyoutPrice }));
                }
            }
        }

        private void RenderSellFromBag()
        {
            RoleDetail role = PlayerModel.Role;
            if (role == null) return;
            int shown = 0;
            for (int index = 0; index < role.BagItems.Count; index++)
            {
                ItemData item = role.BagItems[index];
                if (item.Bound) continue;
                shown++;
                cfg.ItemConfig cfg = ConfigManager.GetItem(item.ItemId);
                string itemName = cfg != null ? cfg.Name : $"道具#{item.ItemId}";
                long capturedUid = item.Uid;
                MmoModalHelper.AddActionRow(
                    _listContent,
                    $"{itemName} x{item.Count}（可交易）",
                    "建议上架：起拍 10 钻 / 一口价 50 钻 / 寄售 24 小时",
                    "上架 1 个",
                    MmoModalHelper.ColBtnSuccess,
                    () => NetClient.Send(new AuctionSellReq
                    {
                        ItemUid = capturedUid,
                        Count = 1,
                        StartPrice = 10,
                        BuyoutPrice = 50,
                        DurationHours = 24
                    }));
            }
            if (shown == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, "背包中暂无可交易的非绑定物品");
            }
        }
    }
}
