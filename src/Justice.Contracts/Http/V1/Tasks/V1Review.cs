namespace Justice.Contracts;

public sealed record V1Review(
    Guid ReportId,
    Guid ManagerId,
    string Decision,
    string? Comment,
    DateTimeOffset ReviewedAt,
    IReadOnlyList<V1Interval> ReviewedIntervals);
