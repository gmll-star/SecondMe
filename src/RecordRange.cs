using System;

namespace SecondMe
{
    // Pickers display local whole seconds. Query UTC ticks with a half-open upper bound.
    sealed class RecordRange
    {
        public readonly DateTime StartUtc,EndUtc;
        public RecordRange(DateTime first,DateTime last)
        {
            StartUtc=LocalSecond(first).ToUniversalTime();
            EndUtc=LocalSecond(last).ToUniversalTime().AddSeconds(1);
            if(EndUtc<=StartUtc) throw new ArgumentException("结束时间不能早于开始时间。");
        }
        static DateTime LocalSecond(DateTime time)
        {
            var local=new DateTime(time.Ticks-time.Ticks%TimeSpan.TicksPerSecond,DateTimeKind.Unspecified);
            if(TimeZoneInfo.Local.IsInvalidTime(local)) throw new ArgumentException("所选时间在本地时区不存在，请调整。");
            return local;
        }
    }
}
