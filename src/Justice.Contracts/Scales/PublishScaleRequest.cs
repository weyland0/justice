namespace Justice.Contracts;

public sealed record PublishScaleRequest(DateTimeOffset EffectiveAt)
{
    public long Version { get; init; } = 1;
}
