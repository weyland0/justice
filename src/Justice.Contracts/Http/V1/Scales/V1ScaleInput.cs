namespace Justice.Contracts;

public sealed record V1ScaleInput(
    string Name,
    IReadOnlyList<AttributeDefinition> AttributeDefinitions,
    IReadOnlyList<ScaleRule> Rules,
    long? Version = null);
