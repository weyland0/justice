namespace Justice.Contracts;

public sealed record V1PaymentCreate(
    Guid EmployeeId,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal Salary,
    decimal? Bonus,
    string Reason,
    string StatisticsRevision);
