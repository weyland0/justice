namespace Justice.Contracts;

public sealed record V1IntervalEdit(long Version, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Reason);
