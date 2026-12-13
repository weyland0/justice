namespace Justice.Contracts;

public sealed record V1ReportRequest(long Version, string Text, string? Link);
