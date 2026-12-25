using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Rank
{
    /*
     功能：独立「全服多维排行榜」窗口（6 维度切换：跨服战力/本服战力/等级/无尽爬塔/跨服竞技/公会战力）。
     */
    public sealed class RankModalUI : BaseUI
    {
        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.RankModalUI));
            AddEventListener(EventConst.RankUpdatedEvent, RefreshList);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "全服多维排行榜";
            RefreshList();
        }

        private void RefreshList()
        {
            if (_subtitleText != null)
            {
                _subtitleText.text = RankModel.MyRank > 0
                    ? $"当前我的排名：第 {RankModel.MyRank} 名 | 数值：{RankModel.MyScore}"
                    : "当前我的排名：暂未上榜";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.AddTabButton(_tabBar, "跨服战力", RankModel.ActiveType == RankType.RankTypeCrossPower, () => RankApi.GetRankList(RankType.RankTypeCrossPower));
            MmoModalHelper.AddTabButton(_tabBar, "本服战力", RankModel.ActiveType == RankType.RankTypePower, () => RankApi.GetRankList(RankType.RankTypePower));
            MmoModalHelper.AddTabButton(_tabBar, "本服等级", RankModel.ActiveType == RankType.RankTypeLevel, () => RankApi.GetRankList(RankType.RankTypeLevel));
            MmoModalHelper.AddTabButton(_tabBar, "无尽爬塔", RankModel.ActiveType == RankType.RankTypeTower, () => RankApi.GetRankList(RankType.RankTypeTower));
            MmoModalHelper.AddTabButton(_tabBar, "竞技积分", RankModel.ActiveType == RankType.RankTypeArena, () => RankApi.GetRankList(RankType.RankTypeArena));
            MmoModalHelper.AddTabButton(_tabBar, "公会战力", RankModel.ActiveType == RankType.RankTypeGuild, () => RankApi.GetRankList(RankType.RankTypeGuild));

            MmoModalHelper.ClearContainer(_actionBar);
            MmoModalHelper.ClearContainer(_listContent);

            if (RankModel.Entries.Count == 0)
            {
                MmoModalHelper.AddInfoRow(_listContent, "该榜单暂无上榜记录");
                return;
            }

            for (int index = 0; index < RankModel.Entries.Count; index++)
            {
                RankEntry entry = RankModel.Entries[index];
                string profName = entry.Profession > 0 ? (ConfigManager.GetProfession(entry.Profession)?.Name ?? string.Empty) : "公会";
                MmoModalHelper.AddInfoRow(
                    _listContent,
                    $"第 {entry.Rank} 名 · [{entry.SectorId}服] {entry.Name}  {profName} Lv.{entry.Level}",
                    $"上榜数值：{entry.Score}");
            }
        }
    }
}
