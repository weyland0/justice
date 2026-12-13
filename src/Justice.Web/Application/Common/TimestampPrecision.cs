namespace Justice.Web.Application.Common;

internal static class TimestampPrecision
{
    public static DateTimeOffset Milliseconds(DateTimeOffset value)
    {
        var ticks = value.UtcTicks;
        return new DateTimeOffset(ticks - ticks % TimeSpan.TicksPerMillisecond, TimeSpan.Zero);
    }
}
