namespace Justice.Contracts;

public enum WorkStatus
{
    Assigned, InProgress, InReview, ChangesRequested, Accepted
}
public enum TimerState
{
    Idle, Running, Paused, Finished
}
public enum TimerAction
{
    Start, Pause, Resume, Finish
}
public enum ReviewDecision
{
    Return, Accept
}

public sealed record AssignTaskRequest(Guid EmployeeId, string Title, string Description,
    string ExpectedResult, Guid ScaleOptionId);
public sealed record TimerCommandRequest(TimerAction Action, Guid RequestId)
{
    public long Version
    {
        get; init;
    }
    public Guid? IntervalId
    {
        get; init;
    }
}
public sealed record SubmitReportRequest(string Text, string? Link, long Version, Guid RequestId);
public sealed record ReviewReportRequest(Guid ReportId, ReviewDecision Decision, string? Comment,
    long Version, Guid RequestId);
public sealed record CorrectIntervalRequest(Guid IntervalId, DateTimeOffset Start, DateTimeOffset End,
    string Reason, long Version)
{
    public Guid RequestId
    {
        get; init;
    }
    public bool CloseOpen
    {
        get; init;
    }
}

public sealed record TimerDto(TimerState State, DateTimeOffset ServerNow,
    DateTimeOffset? ActiveSince, long AccumulatedSeconds);
public sealed record IntervalDto(Guid Id, DateTimeOffset Start, DateTimeOffset? End, long Version);
public sealed record ReportDto(Guid Id, int Revision, string Text, string? Link,
    DateTimeOffset SubmittedAt, ReviewDecision? Decision, string? Comment,
    string? ReviewerName, DateTimeOffset? ReviewedAt)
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
public sealed record WorkTaskDto(Guid Id, Guid EmployeeId, string EmployeeName, string Title,
    string Description, string ExpectedResult, Guid ScaleVersionId, decimal Coefficient,
    WorkStatus Status, long Version, TimerDto Timer, DateTimeOffset? AcceptedAt,
    decimal? ActualHours, decimal? WeightedHours, IReadOnlyList<IntervalDto> Intervals,
    IReadOnlyList<ReportDto> Reports)
{
    public DateTimeOffset CreatedAt
    {
        get; init;
    }
    public Dictionary<string, string> Attributes { get; init; } = [];
    public long ActualMilliseconds
    {
        get; init;
    }
    public decimal WeightedMilliseconds
    {
        get; init;
    }
}

public interface IWorkflow
{
    Task<IReadOnlyList<WorkTaskDto>> ListAsync(Guid actor, WorkStatus? status = null, CancellationToken cancellationToken = default);
    Task<WorkTaskDto> GetAsync(Guid actor, Guid taskId, CancellationToken cancellationToken = default);
    Task<WorkTaskDto> AssignAsync(Guid actor, AssignTaskRequest input, CancellationToken cancellationToken = default);
    Task<WorkTaskDto> TimerAsync(Guid actor, Guid taskId, TimerCommandRequest input, CancellationToken cancellationToken = default);
    Task<WorkTaskDto> SubmitAsync(Guid actor, Guid taskId, SubmitReportRequest input, CancellationToken cancellationToken = default);
    Task<WorkTaskDto> ReviewAsync(Guid actor, Guid taskId, ReviewReportRequest input, CancellationToken cancellationToken = default);
    Task<WorkTaskDto> CorrectAsync(Guid actor, Guid taskId, CorrectIntervalRequest input, CancellationToken cancellationToken = default);
}
