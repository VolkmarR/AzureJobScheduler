namespace AzureJobScheduler.Web.Data;

internal static class UtcTimestamp
{
    private const long TicksPerMicrosecond = TimeSpan.TicksPerMillisecond / 1_000;

    public static DateTime From(DateTimeOffset value)
    {
        var utc = value.UtcDateTime;
        return new DateTime(
            utc.Ticks - utc.Ticks % TicksPerMicrosecond,
            DateTimeKind.Utc);
    }
}
