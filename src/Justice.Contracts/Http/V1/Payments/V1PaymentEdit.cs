namespace Justice.Contracts;

public sealed record V1PaymentEdit(long Version, decimal Salary, decimal? Bonus, string Reason, string StatisticsRevision);
