namespace Justice.Contracts;

public sealed record V1ReviewRequest(long TaskVersion, string Decision, string? Comment);
