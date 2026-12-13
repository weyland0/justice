namespace Justice.Contracts;

public sealed record WorkTaskDto(
    Guid Id,
    Guid EmployeeId,
    string EmployeeName,
    string Title,
    string Description,
    string ExpectedResult,
    Guid ScaleVersionId,
    decimal Coefficient,
    WorkStatus Status,
    long Version,
    TimerDto Timer,
    DateTimeOffset? AcceptedAt,
    decimal? ActualHours,
    decimal? WeightedHours,
    IReadOnlyList<IntervalDto> Intervals,
    IReadOnlyList<ReportDto> Reports)
{
    public DateTimeOffset CreatedAt
    {
        get; init;
    }
    public Dictionary<string, string> Attributes { get; init; } = [];
    public long ActualMilliseconds
    {
        get; init;
    }
    public decimal WeightedMilliseconds
    {
        get; init;
    }
}
