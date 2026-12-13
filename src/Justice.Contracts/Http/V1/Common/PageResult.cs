namespace Justice.Contracts;

// HTTP v1 DTOs follow the functional specification. UI-specific projections stay separate.
public sealed record PageResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
