namespace Justice.Contracts;

public sealed record V1Task(
    Guid Id,
    long Version,
    string Title,
    string Description,
    string ExpectedResult,
    Guid EmployeeId,
    Dictionary<string, string> Attributes,
    DateTimeOffset CreatedAt,
    string Status,
    Guid ScaleId,
    decimal Coefficient,
    DateTimeOffset? AcceptedAt,
    Guid? ActiveIntervalId);
