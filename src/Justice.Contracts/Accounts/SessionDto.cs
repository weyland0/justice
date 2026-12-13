namespace Justice.Contracts;

public sealed record SessionDto(UserDto User, string AccessToken)
{
    public DateTimeOffset ExpiresAt
    {
        get; init;
    }
    public string Timezone { get; init; } = "Europe/Moscow";
}
