using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using SimpleRustActor.HotUpdate.RedPoint;

namespace SimpleRustActor.HotUpdate.Modules.Player
{
    /*
     功能：主角档案同步、货币更新、业务跨日刷新与红点状态接收控制器。
     */
    public static class PlayerCtrl
    {
        public static void Init()
        {
            EventBus.On(EventConst.SessionResetEvent, OnEventSessionReset);
            NetClient.AddMsgListener<PlayerInfoPush>(OnMsgPlayerInfoPush);
            NetClient.AddMsgListener<CurrencyUpdatePush>(OnMsgCurrencyUpdatePush);
            NetClient.AddMsgListener<PlayerDayChangedPush>(OnMsgPlayerDayChangedPush);
            NetClient.AddMsgListener<RedPointSyncPush>(OnMsgRedPointSyncPush);
        }

        public static void UpdateDetail(RoleDetail detail, int sectorId, bool isCrossServer)
        {
            PlayerModel.SetDetail(detail, sectorId, isCrossServer);
            EventBus.Emit(EventConst.PlayerUpdatedEvent);
        }

        private static void OnEventSessionReset()
        {
            PlayerModel.Clear();
        }

        private static void OnMsgPlayerInfoPush(PlayerInfoPush push)
        {
            if (push.Role != null)
            {
                PlayerModel.SetDetail(push.Role, PlayerModel.SectorId, PlayerModel.IsCrossServer);
                EventBus.Emit(EventConst.PlayerUpdatedEvent);
            }
        }

        private static void OnMsgCurrencyUpdatePush(CurrencyUpdatePush push)
        {
            PlayerModel.ApplyCurrencyUpdate(push);
            EventBus.Emit(EventConst.PlayerUpdatedEvent);
        }

        private static void OnMsgPlayerDayChangedPush(PlayerDayChangedPush push)
        {
            if (PlayerModel.Role != null)
            {
                PlayerModel.Role.TodaySigned = false;
            }
            ToastManager.Show($"已进入新的一天（{push.NewLogicalDay}），每日签到与日常已刷新", ToastKindConst.Info);
            EventBus.Emit(EventConst.PlayerUpdatedEvent);
        }

        private static void OnMsgRedPointSyncPush(RedPointSyncPush push)
        {
            RedPointTree.ApplyServerSync(push);
        }
    }
}
