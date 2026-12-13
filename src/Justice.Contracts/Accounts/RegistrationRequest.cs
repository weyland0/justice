namespace Justice.Contracts;

public sealed record RegistrationRequest(string Login, string DisplayName, string Password)
{
    public string? PasswordConfirmation
    {
        get; init;
    }
}
