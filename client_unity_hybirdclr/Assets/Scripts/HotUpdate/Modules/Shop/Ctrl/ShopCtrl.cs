using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Shop
{
    public static class ShopCtrl
    {
        public static void Init()
        {
            EventBus.On(EventConst.SessionResetEvent, () => ShopModel.Clear());
            NetClient.AddMsgListener<ShopListResp>(OnMsgShopListResp);
            NetClient.AddMsgListener<ShopListPush>(OnMsgShopListPush);
            NetClient.AddMsgListener<ShopBuyResp>(OnMsgShopBuyResp);
        }

        public static void OpenModal()
        {
            UIManager.ShowModal(UIWindowConst.ShopModalUI);
            ShopApi.GetShopList(0);
        }

        private static void OnMsgShopListResp(ShopListResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            ShopModel.SetItems(resp.Items);
            EventBus.Emit(EventConst.ShopUpdatedEvent);
        }

        private static void OnMsgShopListPush(ShopListPush push)
        {
            ShopModel.SetItems(push.Items);
            EventBus.Emit(EventConst.ShopUpdatedEvent);
        }

        private static void OnMsgShopBuyResp(ShopBuyResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            ShopItemView updated = ShopModel.UpdateBoughtToday(resp.ShopItemId, resp.BoughtToday);
            EventBus.Emit(EventConst.ShopUpdatedEvent);
            bool isFree = updated != null && updated.Price == 0;
            ToastManager.Show(isFree ? "领取成功！" : "购买成功！", ToastKindConst.Ok);
            ShopApi.GetShopList(0);
        }
    }
}
