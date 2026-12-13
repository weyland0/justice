namespace Justice.Contracts;

public sealed record V1TaskDetail(
    V1Task Task,
    IReadOnlyList<V1Interval> Intervals,
    IReadOnlyList<V1Report> Reports,
    IReadOnlyList<V1Review> Reviews,
    IReadOnlyList<V1Audit> Audit,
    DateTimeOffset ServerNow);
