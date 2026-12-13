namespace Justice.Contracts;

public sealed record V1Interval(
    Guid Id,
    Guid TaskId,
    Guid EmployeeId,
    long Version,
    DateTimeOffset StartUtc,
    DateTimeOffset? EndUtc);
