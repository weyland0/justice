namespace Justice.Contracts;

public sealed record ApiError(string Code, string Message, string? Field = null, long? CurrentVersion = null);
