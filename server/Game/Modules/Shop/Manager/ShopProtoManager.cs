using Common.Db;
using Common.Di;
using Common.Modules.Shop;
using Common.Time;
using Proto;

namespace Game.Modules.Shop.Manager;

/*
 功能：多页签商城下行 Protobuf 协议组装管理器，统一收口商城列表视图构建逻辑。
 */
public sealed class ShopProtoManager
{
    [Inject] private ShopConfigModule _shopConfigModule = null!;
    [Inject] private ShopManager _shopManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内，协议组装）结合商城配置表与角色当日限购计数，按页签过滤组装 ShopListResp。
     */
    public ShopListResp BuildShopListResp(DbRole role, int tabTypeFilter)
    {
        // 1. 获取当日日期键并初始化商城列表响应对象
        var dayKey = GameClock.Global.CurrentDayKey();
        var response = new ShopListResp { Code = ErrorCode.ErrOk };

        // 2. 遍历全部商城商品配置，按页签筛选并填充当日已购数量视图
        foreach (var shopConfig in _shopConfigModule.AllItems)
        {
            if (tabTypeFilter > 0 && shopConfig.TabType != tabTypeFilter)
            {
                continue;
            }
            response.Items.Add(new ShopItemView
            {
                ShopItemId = shopConfig.ShopItemId,
                TabType = shopConfig.TabType,
                ItemId = shopConfig.ItemId,
                ItemCount = shopConfig.ItemCount,
                CurrencyType = shopConfig.CurrencyType,
                Price = shopConfig.Price,
                DailyLimit = shopConfig.DailyLimit,
                BoughtToday = _shopManager.GetShopPurchasedCount(role, dayKey, shopConfig.ShopItemId)
            });
        }
        return response;
    }
}
