namespace Justice.Contracts;

public sealed record V1IntervalClose(long Version, DateTimeOffset EndUtc, string Reason);
