using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Shop
{
    public static class ShopModel
    {
        public static List<ShopItemView> Items { get; private set; } = new List<ShopItemView>();

        public static void SetItems(List<ShopItemView> items)
        {
            Items = items ?? new List<ShopItemView>();
        }

        public static ShopItemView UpdateBoughtToday(int shopItemId, int boughtToday)
        {
            for (int index = 0; index < Items.Count; index++)
            {
                if (Items[index].ShopItemId == shopItemId)
                {
                    Items[index].BoughtToday = boughtToday;
                    return Items[index];
                }
            }
            return null;
        }

        public static void Clear()
        {
            Items = new List<ShopItemView>();
        }
    }
}
