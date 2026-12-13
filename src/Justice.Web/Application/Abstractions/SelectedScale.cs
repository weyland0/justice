namespace Justice.Web.Application.Abstractions;

public sealed record SelectedScale(Guid ScaleId, decimal Coefficient)
{
    public string AttributesJson { get; init; } = "{}";
}
