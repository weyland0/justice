namespace Justice.Contracts;

public sealed record ReviewReportRequest(Guid ReportId, ReviewDecision Decision, string? Comment, long Version, Guid RequestId);
