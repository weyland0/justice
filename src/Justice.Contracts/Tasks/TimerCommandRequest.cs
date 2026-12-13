namespace Justice.Contracts;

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
