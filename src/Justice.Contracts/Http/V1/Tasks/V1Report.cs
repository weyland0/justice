namespace Justice.Contracts;

public sealed record V1Report(
    Guid Id,
    Guid TaskId,
    int Number,
    string Text,
    string? Link,
    DateTimeOffset SentAt,
    Guid SenderId,
    IReadOnlyList<V1Interval> IntervalsSnapshot);
