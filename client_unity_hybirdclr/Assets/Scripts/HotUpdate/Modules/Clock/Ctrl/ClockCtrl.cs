using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Clock
{
    /*
     功能：分布式逻辑时钟控制器，响应心跳校时与运维调时推送，并每秒驱动逻辑时钟刷新。
     */
    public static class ClockCtrl
    {
        private static float _tickAcc;

        /// <summary>初始化逻辑时钟模型并注册心跳与服务端调时监听</summary>
        public static void Init()
        {
            // 1. 重置时钟模型与帧累计计时器
            ClockModel.Reset();
            _tickAcc = 0f;

            // 2. 注册心跳回包与逻辑时钟同步推送监听
            NetClient.AddMsgListener<HeartBeatResp>(OnMsgHeartBeatResp);
            NetClient.AddMsgListener<GameTimeSyncPush>(OnMsgGameTimeSyncPush);
        }

        /// <summary>按固定时间间隔推进本地逻辑时钟并广播刷新事件</summary>
        public static void Tick(float dt)
        {
            // 1. 累加帧时间，未达到刷新间隔则直接返回
            _tickAcc += dt;
            if (_tickAcc < GameConst.ClockTickIntervalSeconds) return;

            // 2. 扣除刷新间隔并基于偏移量刷新当前逻辑时间
            _tickAcc -= GameConst.ClockTickIntervalSeconds;
            ClockModel.RefreshNow();

            // 3. 派发时钟更新事件驱动界面刷新
            EventBus.Emit(EventConst.ClockUpdatedEvent);
        }

        /// <summary>使用服务端下发的逻辑时间戳校准本地时钟偏移</summary>
        public static void Sync(long serverMs)
        {
            // 1. 更新时钟模型偏移量，成功校准后派发时钟更新事件
            if (ClockModel.SyncServerTime(serverMs))
            {
                EventBus.Emit(EventConst.ClockUpdatedEvent);
            }
        }

        /// <summary>处理心跳响应，利用服务端时间戳校准逻辑时钟</summary>
        private static void OnMsgHeartBeatResp(HeartBeatResp resp)
        {
            // 1. 同步心跳包携带的服务端逻辑时间
            Sync(resp.ServerTime);
        }

        /// <summary>处理服务端主动下发的调时推送并弹出提示</summary>
        private static void OnMsgGameTimeSyncPush(GameTimeSyncPush push)
        {
            // 1. 立即同步服务端最新逻辑时间戳
            Sync(push.ServerTime);

            // 2. 弹出时钟已同步更新的信息提示
            ToastManager.Show("服务端逻辑时钟已同步更新", ToastKindConst.Info);
        }
    }
}
