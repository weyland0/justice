namespace Justice.Contracts;

public sealed record AuditDto(DateTimeOffset OccurredAt, string ActorName, string Action, string Target, string Details);
