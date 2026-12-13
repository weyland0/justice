namespace Justice.Contracts;

public sealed record AssignTaskRequest(Guid EmployeeId, string Title, string Description, string ExpectedResult, Guid ScaleOptionId);
