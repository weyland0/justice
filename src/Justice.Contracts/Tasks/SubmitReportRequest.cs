namespace Justice.Contracts;

public sealed record SubmitReportRequest(string Text, string? Link, long Version, Guid RequestId);
