namespace Justice.Contracts;

public sealed record StatisticsRow(
    Guid TaskId,
    Guid EmployeeId,
    string EmployeeName,
    string Title,
    DateTimeOffset AcceptedAt,
    decimal ActualHours,
    decimal WeightedHours,
    Guid? ReportId)
{
    public long Version
    {
        get; init;
    }
    public decimal Coefficient
    {
        get; init;
    }
    public long ActualMilliseconds
    {
        get; init;
    }
    public decimal WeightedMilliseconds
    {
        get; init;
    }
}
