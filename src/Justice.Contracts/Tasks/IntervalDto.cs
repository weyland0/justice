namespace Justice.Contracts;

public sealed record IntervalDto(Guid Id, DateTimeOffset Start, DateTimeOffset? End, long Version);
