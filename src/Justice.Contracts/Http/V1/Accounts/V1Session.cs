namespace Justice.Contracts;

public sealed record V1Session(
    DateTimeOffset ExpiresAt,
    bool RequirePasswordChange,
    V1User User,
    string? DesktopToken,
    string Timezone);
