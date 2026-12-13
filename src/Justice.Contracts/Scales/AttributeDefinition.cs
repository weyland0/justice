namespace Justice.Contracts;

public sealed record AttributeDefinition(string Code, string Name, IReadOnlyList<AttributeValue> Values);
