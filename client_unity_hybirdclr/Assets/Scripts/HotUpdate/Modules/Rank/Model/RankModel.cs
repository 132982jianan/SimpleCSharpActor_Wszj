using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Rank
{
    public static class RankModel
    {
        public static RankType ActiveType { get; set; } = RankType.RankTypeCrossPower;
        public static int MyRank { get; set; }
        public static long MyScore { get; set; }
        public static List<RankEntry> Entries { get; private set; } = new List<RankEntry>();

        public static void SetResult(RankListResp resp)
        {
            ActiveType = (RankType)resp.RankType;
            MyRank = resp.MyRank;
            MyScore = resp.MyScore;
            Entries = resp.Entries ?? new List<RankEntry>();
        }

        public static void Clear()
        {
            MyRank = 0;
            MyScore = 0L;
            Entries = new List<RankEntry>();
        }
    }
}
