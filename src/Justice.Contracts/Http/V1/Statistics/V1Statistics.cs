namespace Justice.Contracts;

public sealed record V1Statistics(
    DateOnly StartDate,
    DateOnly EndDate,
    string Timezone,
    string Revision,
    int TaskCount,
    long ActualMilliseconds,
    decimal WeightedMilliseconds,
    decimal ActualHours,
    decimal WeightedHours,
    IReadOnlyList<V1StatisticRow> Tasks);
