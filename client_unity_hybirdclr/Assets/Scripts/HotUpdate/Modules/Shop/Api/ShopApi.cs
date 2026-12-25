using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Shop
{
    public static class ShopApi
    {
        public static bool GetShopList(int tabType = 0)
        {
            return NetClient.Send(new ShopListReq { TabType = tabType });
        }

        public static bool Buy(int shopItemId, int buyCount = 1)
        {
            return NetClient.Send(new ShopBuyReq
            {
                ShopItemId = shopItemId,
                BuyCount = buyCount,
            });
        }
    }
}
