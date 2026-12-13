namespace Justice.Contracts;

public sealed record CorrectIntervalRequest(Guid IntervalId, DateTimeOffset Start, DateTimeOffset End, string Reason, long Version)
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
