using cfg;
using Common.Modules.Config;
using Common.Service;

namespace Common.Modules.Shop;

/// <summary>多页签商城策划配置无锁快照模块</summary>
public sealed class ShopConfigModule : IConfigModule, IService
{
    private IReadOnlyDictionary<int, ShopConfig> _itemMap = new Dictionary<int, ShopConfig>();
    private IReadOnlyList<ShopConfig> _itemList = Array.Empty<ShopConfig>();

    public ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Config;
        }
    }

    public IReadOnlyList<ShopConfig> AllItems
    {
        get
        {
            return Volatile.Read(ref _itemList);
        }
    }

    public ShopConfig? GetById(int shopItemId)
    {
        return Volatile.Read(ref _itemMap).TryGetValue(shopItemId, out var shopConfig) ? shopConfig : null;
    }

    public void OnConfigReloaded(Tables tables)
    {
        var list = tables.TbShopConfig.DataList.OrderBy(config => config.ShopItemId).ToList();
        var map = new Dictionary<int, ShopConfig>(list.Count);
        foreach (var shopConfig in list)
        {
            map[shopConfig.ShopItemId] = shopConfig;
        }
        Volatile.Write(ref _itemList, list);
        Volatile.Write(ref _itemMap, map);
    }
}
