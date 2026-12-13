namespace Justice.Contracts;

public sealed record ReportDto(
    Guid Id,
    int Revision,
    string Text,
    string? Link,
    DateTimeOffset SubmittedAt,
    ReviewDecision? Decision,
    string? Comment,
    string? ReviewerName,
    DateTimeOffset? ReviewedAt)
{
    public Guid TaskId
    {
        get; init;
    }
    public Guid SenderId
    {
        get; init;
    }
    public Guid? ReviewerId
    {
        get; init;
    }
    public IReadOnlyList<IntervalDto> IntervalsSnapshot { get; init; } = [];
    public IReadOnlyList<IntervalDto> ReviewedIntervals { get; init; } = [];
}
