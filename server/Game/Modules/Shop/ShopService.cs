using Common.Di;
using Common.Service;
using Game.Modules.Player.Actor;
using Game.Modules.Shop.Manager;
using Proto;

namespace Game.Modules.Shop;

/*
 功能：多页签商城对外唯一服务入口，统一将商城列表查询与购买请求委托至 ShopManager 编排。
 */
public sealed class ShopService : IService
{
    [Inject] private ShopManager _shopManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内）查询指定页签商城商品列表及当日限购进度。
     */
    public Task HandleShopListAsync(PlayerActor playerActor, ShopListReq req)
    {
        return _shopManager.HandleShopListAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验限购与货币余额并完成商城商品购买发货。
     */
    public Task HandleShopBuyAsync(PlayerActor playerActor, ShopBuyReq req)
    {
        return _shopManager.HandleShopBuyAsync(playerActor, req);
    }
}
