namespace Justice.Contracts;

public sealed class JusticeException(
    int statusCode,
    string code,
    string message,
    string? field = null,
    long? currentVersion = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public ApiError Error { get; } = new(code, message, field, currentVersion);
}
