namespace Justice.Contracts;

public sealed record V1TaskCreate(
    string Title,
    string Description,
    string ExpectedResult,
    Guid EmployeeId,
    Dictionary<string, string> Attributes);
