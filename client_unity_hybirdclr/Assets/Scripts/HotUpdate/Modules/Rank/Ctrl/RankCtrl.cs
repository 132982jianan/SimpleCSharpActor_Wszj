using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Rank
{
    public static class RankCtrl
    {
        public static void Init()
        {
            EventBus.On(EventConst.SessionResetEvent, () => RankModel.Clear());
            NetClient.AddMsgListener<RankListResp>(OnMsgRankListResp);
        }

        public static void OpenModal(RankType rankType = RankType.RankTypeCrossPower)
        {
            UIManager.ShowModal(UIWindowConst.RankModalUI);
            RankApi.GetRankList(rankType);
        }

        private static void OnMsgRankListResp(RankListResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
                return;
            }
            RankModel.SetResult(resp);
            EventBus.Emit(EventConst.RankUpdatedEvent);
        }
    }
}
