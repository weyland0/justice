namespace Justice.Contracts;

public sealed record V1PaymentRevision(long Version, Guid AuthorId, DateTimeOffset CreatedAt);
