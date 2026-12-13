namespace Justice.Contracts;

public sealed record V1Scale(
    Guid Id,
    long Version,
    string Name,
    string Status,
    IReadOnlyList<AttributeDefinition> AttributeDefinitions,
    IReadOnlyList<ScaleRule> Rules,
    Guid AuthorId,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? EffectiveFromUtc);
