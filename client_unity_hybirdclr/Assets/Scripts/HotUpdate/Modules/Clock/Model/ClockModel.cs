using SimpleRustActor.AOT.Constant;
using SimpleRustActor.AOT.Core;

namespace SimpleRustActor.HotUpdate.Modules.Clock
{
    /*
     功能：分布式逻辑时钟数据模型，维护服务端逻辑时间偏移量与当前逻辑时间戳。
     */
    public static class ClockModel
    {
        public static long ServerTimeOffset { get; private set; }
        public static long ClockNow { get; private set; }

        /// <summary>重置时间偏移并将当前逻辑时间恢复为本机时间戳</summary>
        public static void Reset()
        {
            // 1. 清零服务端偏移量并读取当前本机毫秒时间戳
            ServerTimeOffset = 0;
            ClockNow = UIRuntimeHelper.NowUnixMs();
        }

        /// <summary>根据服务端逻辑时间戳计算偏移量并更新当前逻辑时间</summary>
        public static bool SyncServerTime(long serverMs)
        {
            // 1. 校验服务端时间戳有效性，非正值直接忽略
            if (serverMs <= 0) return false;

            // 2. 计算服务端与本机的毫秒差值并记录最新逻辑时间
            ServerTimeOffset = serverMs - UIRuntimeHelper.NowUnixMs();
            ClockNow = serverMs;
            return true;
        }

        /// <summary>结合本机时间与服务端偏移量刷新当前逻辑时间戳</summary>
        public static void RefreshNow()
        {
            // 1. 用本机当前时间戳叠加偏移量更新 ClockNow
            ClockNow = UIRuntimeHelper.NowUnixMs() + ServerTimeOffset;
        }

        /// <summary>将当前逻辑时间戳格式化为上海时区日期时间字符串</summary>
        public static string GetLogicalTimeText()
        {
            // 1. 按标准日期时间格式输出上海时区文本
            return UIRuntimeHelper.FormatShanghaiTime(ClockNow, TimeConst.DateTimeFormat);
        }
    }
}
