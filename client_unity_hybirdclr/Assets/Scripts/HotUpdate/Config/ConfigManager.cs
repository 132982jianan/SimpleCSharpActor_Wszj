using System.Collections.Generic;
using cfg;
using Newtonsoft.Json.Linq;
using SimpleRustActor.AOT.HotUpdate;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.Config
{
    /*
     功能：MMO 全量 16 张 Luban cs-newtonsoft-json 强类型配置表管理器，通过 HotUpdateLoader 读取 StreamingAssets/Config/Json/*.json。
     */
    public static class ConfigManager
    {
        private static Tables _tables;
        private static List<RankConfig> _sortedRanks;
        private static List<ShopConfig> _sortedShops;

        public static Tables Tables
        {
            get { return _tables; }
        }

        public static GlobalConfig Global
        {
            get { return _tables != null && _tables.TbGlobalConfig != null ? _tables.TbGlobalConfig.Data : null; }
        }

        public static void Init()
        {
            _tables = new Tables(LoadJsonArray);

            _sortedRanks = new List<RankConfig>(_tables.TbRankConfig.DataList);
            _sortedRanks.Sort((firstRank, secondRank) => firstRank.RankId.CompareTo(secondRank.RankId));

            _sortedShops = new List<ShopConfig>(_tables.TbShopConfig.DataList);
            _sortedShops.Sort((firstShop, secondShop) =>
            {
                int tabCompare = firstShop.TabType.CompareTo(secondShop.TabType);
                return tabCompare != 0 ? tabCompare : firstShop.ShopItemId.CompareTo(secondShop.ShopItemId);
            });

            Debug.Log($"[ConfigManager] MMO Luban 16 表加载完成: maps={_tables.TbMapConfig.DataList.Count}, skills={_tables.TbSkillConfig.DataList.Count}, items={_tables.TbItemConfig.DataList.Count}, shops={_sortedShops.Count}, ranks={_sortedRanks.Count}");
        }

        public static ProfessionConfig GetProfession(int professionId)
        {
            return _tables != null ? _tables.TbProfessionConfig.GetOrDefault(professionId) : null;
        }

        public static MapConfig GetMap(int mapId)
        {
            return _tables != null ? _tables.TbMapConfig.GetOrDefault(mapId) : null;
        }

        public static SkillConfig GetSkill(int skillId)
        {
            return _tables != null ? _tables.TbSkillConfig.GetOrDefault(skillId) : null;
        }

        public static ItemConfig GetItem(int itemId)
        {
            return _tables != null ? _tables.TbItemConfig.GetOrDefault(itemId) : null;
        }

        public static RankConfig GetRank(int rankId)
        {
            return _tables != null ? _tables.TbRankConfig.GetOrDefault(rankId) : null;
        }

        public static IReadOnlyList<RankConfig> GetRankList()
        {
            return _sortedRanks ?? (IReadOnlyList<RankConfig>)System.Array.Empty<RankConfig>();
        }

        public static ShopConfig GetShop(int shopItemId)
        {
            return _tables != null ? _tables.TbShopConfig.GetOrDefault(shopItemId) : null;
        }

        public static IReadOnlyList<ShopConfig> GetShopList()
        {
            return _sortedShops ?? (IReadOnlyList<ShopConfig>)System.Array.Empty<ShopConfig>();
        }

        private static JArray LoadJsonArray(string fileName)
        {
            string rawJson = HotUpdateLoader.Current.ReadConfigJson(fileName);
            return JArray.Parse(rawJson);
        }
    }
}
