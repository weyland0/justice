namespace Justice.Contracts;

public sealed record V1StatisticRow(
    Guid TaskId,
    Guid EmployeeId,
    DateTimeOffset AcceptedAt,
    decimal Coefficient,
    long ActualMilliseconds,
    decimal WeightedMilliseconds);
