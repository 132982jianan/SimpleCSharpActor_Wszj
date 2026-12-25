using System;

namespace SimpleRustActor.HotUpdate.Core
{
    /*
     功能：客户端文本与数值格式化工具。
     */
    public static class FormatUtil
    {
        public static string Trim(string value)
        {
            return value == null ? string.Empty : value.Trim();
        }

        public static string FormatNumber(long value)
        {
            if (value >= 100000000L)
            {
                return $"{value / 100000000.0:F2}亿";
            }
            if (value >= 10000L)
            {
                return $"{value / 10000.0:F1}万";
            }
            return value.ToString();
        }

        public static string FormatTimeShort(long epochMillis)
        {
            if (epochMillis <= 0L)
            {
                return "--:--:--";
            }
            DateTimeOffset shanghaiTime = DateTimeOffset.FromUnixTimeMilliseconds(epochMillis).ToOffset(TimeSpan.FromHours(8));
            return shanghaiTime.ToString("HH:mm:ss");
        }
    }
}
