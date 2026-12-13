namespace Justice.Web.Infrastructure.Time;

public sealed class CompanyTime(IConfiguration configuration)
{
    public TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById(configuration["Justice:TimeZone"] ?? "Europe/Moscow");

    public DateTimeOffset StartOfDay(DateOnly date)
    {
        return new(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), Zone));
    }
}
