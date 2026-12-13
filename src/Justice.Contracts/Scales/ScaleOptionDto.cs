namespace Justice.Contracts;

public sealed record ScaleOptionDto(Guid Id, string Novelty, string Qualification, decimal Coefficient)
{
    public Dictionary<string, string> Attributes { get; init; } = [];
}
