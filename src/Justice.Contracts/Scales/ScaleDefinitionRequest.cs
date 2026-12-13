namespace Justice.Contracts;

public sealed record ScaleDefinitionRequest(
    string Name,
    IReadOnlyList<AttributeDefinition> AttributeDefinitions,
    IReadOnlyList<ScaleRule> Rules,
    long Version = 1);
