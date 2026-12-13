namespace Justice.Contracts;

public sealed record PaymentRevisionDto(
    long Version,
    decimal Salary,
    decimal? Bonus,
    string Reason,
    DateTimeOffset SavedAt,
    string AuthorName,
    StatisticsDto Statistics);
