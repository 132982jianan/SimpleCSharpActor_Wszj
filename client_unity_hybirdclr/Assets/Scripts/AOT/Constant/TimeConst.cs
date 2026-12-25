namespace SimpleRustActor.AOT.Constant
{
    /*
     功能：分布式逻辑时钟时区偏移与统一时间格式模板常量总表。
     */
    public static class TimeConst
    {
        public const int ShanghaiUtcOffsetHours = 8;
        public const string InvalidTimePlaceholder = "--";
        public const string DateTimeFormat = "yyyy/MM/dd HH:mm:ss";
        public const string ShortDateTimeFormat = "MM/dd HH:mm";
        public const string LogicDayFormat = "yyyy-MM-dd";
    }
}
