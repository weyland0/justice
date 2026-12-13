namespace Justice.Contracts;

public sealed record TimerDto(
    TimerState State,
    DateTimeOffset ServerNow,
    DateTimeOffset? ActiveSince,
    long AccumulatedSeconds);
