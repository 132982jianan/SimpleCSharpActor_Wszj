using Common.Di;
using Game.ClientMessage;
using Game.Modules.Shop;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Shop.Handler;

/// <summary>商城购买处理器</summary>
public sealed class ShopBuyHandler : IPlayerRequestHandler<ShopBuyReq>
{
    [Inject] private ShopService _shopService = null!;

    public Task HandleAsync(PlayerActor playerActor, ShopBuyReq shopBuyReq)
    {
        return _shopService.HandleShopBuyAsync(playerActor, shopBuyReq);
    }
}