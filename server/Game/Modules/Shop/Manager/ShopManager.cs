using Common.Di;
using Common.Modules.Shop;
using Common.Time;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Shop.Manager;

/*
 功能：多页签商城限购与购买结算管理器，在 PlayerActor 邮箱内串行校验限购次数、扣减货币并发放商品道具。
 */
public sealed class ShopManager
{
    [Inject] private ShopConfigModule _shopConfigModule = null!;
    [Inject] private ShopProtoManager _shopProtoManager = null!;
    [Inject] private PlayerService _playerService = null!;

    /*
     功能：（Game.PlayerActor 邮箱内）按页签过滤组装商城商品列表（含当日已购数量）并推送给客户端。
     */
    public Task HandleShopListAsync(PlayerActor playerActor, ShopListReq listReq)
    {
        // 1. 通过 ShopProtoManager 按页签组装商品视图并推送给玩家
        var state = playerActor.MustState();
        var response = _shopProtoManager.BuildShopListResp(state.DbRole, listReq.TabType);
        _playerService.PushToPlayer(state, response);
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验商品配置、每日限购上限与对应货币余额，扣费后累计限购记录并发放道具至背包。
     */
    public async Task HandleShopBuyAsync(PlayerActor playerActor, ShopBuyReq buyReq)
    {
        // 1. 校验商城商品配置是否存在并规范化购买份数
        var state = playerActor.MustState();
        var role = state.DbRole;
        var shopCfg = _shopConfigModule.GetById(buyReq.ShopItemId);
        var buyCount = Math.Max(1, buyReq.BuyCount);
        if (shopCfg is null)
        {
            _playerService.PushToPlayer(state, new ShopBuyResp { Code = ErrorCode.ShopItemNotFound });
            return;
        }

        // 2. 校验当日限购次数是否超出配置上限
        var dayKey = GameClock.Global.CurrentDayKey();
        var boughtToday = GetShopPurchasedCount(role, dayKey, shopCfg.ShopItemId);
        if (shopCfg.DailyLimit > 0 && boughtToday + buyCount > shopCfg.DailyLimit)
        {
            _playerService.PushToPlayer(state, new ShopBuyResp { Code = ErrorCode.ShopLimitReached });
            return;
        }

        // 3. 计算总价并扣除对应货币，余额不足直接返回错误码
        var totalCost = shopCfg.Price * buyCount;
        if (totalCost > 0L && !_playerService.TrySpendCurrency(role, (CurrencyType)shopCfg.CurrencyType, totalCost))
        {
            _playerService.PushToPlayer(state, new ShopBuyResp { Code = ErrorCode.CurrencyNotEnough });
            return;
        }

        // 4. 累加当日限购记录、发放商品道具、同步货币并下发购买成功回执
        var newBought = IncrementShopPurchased(role, dayKey, shopCfg.ShopItemId, buyCount);
        await _playerService.AddItemToBagAsync(state, shopCfg.ItemId, shopCfg.ItemCount * buyCount, bound: false);
        _playerService.PushCurrencyUpdate(state);

        _playerService.PushToPlayer(state, new ShopBuyResp
        {
            Code = ErrorCode.ErrOk,
            ShopItemId = shopCfg.ShopItemId,
            BoughtToday = newBought
        });
    }

    /*
     功能：（Game.PlayerActor 邮箱内）读取角色在指定日期对某商城商品的累计已购数量。
     */
    public int GetShopPurchasedCount(Common.Db.DbRole dbRole, string dayKey, int shopItemId)
    {
        if (dbRole.ShopDailyPurchased.TryGetValue(dayKey, out var dailyMap)
            && dailyMap.TryGetValue(shopItemId.ToString(), out var purchasedCount))
        {
            return purchasedCount;
        }
        return 0;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）累加角色在指定日期对某商城商品的已购数量并返回最新累计值。
     */
    public int IncrementShopPurchased(Common.Db.DbRole dbRole, string dayKey, int shopItemId, int buyCount)
    {
        // 1. 按日期键获取或初始化当日限购字典
        if (!dbRole.ShopDailyPurchased.TryGetValue(dayKey, out var dailyMap))
        {
            dailyMap = new Dictionary<string, int>();
            dbRole.ShopDailyPurchased[dayKey] = dailyMap;
        }

        // 2. 累加目标商品的当日已购次数并回写字典
        var itemKey = shopItemId.ToString();
        dailyMap.TryGetValue(itemKey, out var currentCount);
        var nextCount = currentCount + buyCount;
        dailyMap[itemKey] = nextCount;
        return nextCount;
    }
}
