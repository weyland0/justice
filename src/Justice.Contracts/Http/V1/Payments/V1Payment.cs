namespace Justice.Contracts;

public sealed record V1Payment(
    Guid Id,
    Guid EmployeeId,
    DateOnly StartDate,
    DateOnly EndDate,
    long Version,
    string Currency,
    decimal Salary,
    decimal? Bonus,
    string Reason,
    Guid AuthorId,
    DateTimeOffset CreatedAt,
    V1Statistics StatisticsSnapshot,
    IReadOnlyList<V1PaymentRevision> Revisions);
