namespace Justice.Contracts;

public sealed record SavePaymentRequest(
    Guid EmployeeId,
    DateOnly From,
    DateOnly To,
    decimal Salary,
    decimal? Bonus,
    string Reason,
    long? Version,
    Guid RequestId)
{
    public string StatisticsRevision { get; init; } = "";
}
