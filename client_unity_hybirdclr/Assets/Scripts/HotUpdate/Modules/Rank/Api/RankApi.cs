using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Rank
{
    public static class RankApi
    {
        public static bool GetRankList(RankType rankType, int topN = GameConst.DefaultTopN)
        {
            return NetClient.Send(new RankListReq
            {
                RankType = (int)rankType,
                TopN = topN,
            });
        }
    }
}
