namespace Justice.Contracts;

public sealed record StatisticsDto(
    DateOnly From,
    DateOnly To,
    int TaskCount,
    decimal ActualHours,
    decimal WeightedHours,
    IReadOnlyList<StatisticsRow> Tasks)
{
    public string Timezone { get; init; } = "Europe/Moscow";
    public string Revision { get; init; } = "";
    public long ActualMilliseconds
    {
        get; init;
    }
    public decimal WeightedMilliseconds
    {
        get; init;
    }
}
