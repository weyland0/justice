namespace Justice.Contracts;

public sealed record CreateScaleRequest(string Name, IReadOnlyList<ScaleOptionInput> Options);
