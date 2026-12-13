namespace Justice.Contracts;

public sealed record V1Audit(
    Guid Id,
    string ObjectType,
    Guid ObjectId,
    string Action,
    Guid AuthorId,
    DateTimeOffset AtUtc,
    string? Reason,
    object? Before,
    object? After);
