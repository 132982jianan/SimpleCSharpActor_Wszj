using Common.Di;
using Game.ClientMessage;
using Game.Modules.Shop;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Shop.Handler;

/// <summary>商城货架查询处理器</summary>
public sealed class ShopListHandler : IPlayerRequestHandler<ShopListReq>
{
    [Inject] private ShopService _shopService = null!;

    public Task HandleAsync(PlayerActor playerActor, ShopListReq shopListReq)
    {
        return _shopService.HandleShopListAsync(playerActor, shopListReq);
    }
}