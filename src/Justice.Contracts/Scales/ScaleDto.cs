namespace Justice.Contracts;

public sealed record ScaleDto(Guid Id, string Name, DateTimeOffset? EffectiveAt, IReadOnlyList<ScaleOptionDto> Options)
{
    public long Version { get; init; } = 1;
    public Guid AuthorId
    {
        get; init;
    }
    public DateTimeOffset? ApprovedAt
    {
        get; init;
    }
    public IReadOnlyList<AttributeDefinition> AttributeDefinitions { get; init; } = [];
}
