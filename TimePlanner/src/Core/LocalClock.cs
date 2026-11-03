using System;

namespace TimePlanner.Core
{
    /// <summary>
    /// 本机时间入口。当前不改变界面，后续需要时间显示、倒计时或联网时间校准时统一从这里取。
    /// </summary>
    public static class LocalClock
    {
        public static DateTime Now { get { return DateTime.Now; } }
        public static DateTime Today { get { return DateTime.Today; } }
        public static DateTime UtcNow { get { return DateTime.UtcNow; } }
        public static TimeZoneInfo Zone { get { return TimeZoneInfo.Local; } }
        public static TimeSpan Offset { get { return Zone.GetUtcOffset(Now); } }

        public static string FormatNow()
        {
            return Now.ToString("yyyy-MM-dd HH:mm:ss");
        }
    }
}
