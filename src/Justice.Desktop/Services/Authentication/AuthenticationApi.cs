using System.Net.Http;
using System.Text.Json;
using Justice.Contracts;

namespace Justice.Desktop.Services;

internal sealed class AuthenticationApi(JusticeHttpClient transport, SessionTokenStore tokens)
{
    public async Task RegisterAsync(RegistrationRequest request, CancellationToken cancellationToken)
    {
        await transport.SendAsync<object>(
            HttpMethod.Post,
            "/api/v1/auth/register",
            new V1Register(request.DisplayName, request.Login, request.Password, request.PasswordConfirmation ?? ""),
            null,
            cancellationToken);
    }

    public async Task<UserDto> SignInAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var session = await transport.SendAsync<V1Session>(
            HttpMethod.Post,
            "/api/v1/auth/login",
            new V1Login(request.Login, request.Password, "DESKTOP"),
            null,
            cancellationToken);
        tokens.Clear();
        tokens.Set(session.DesktopToken ?? throw new JsonException("Нет токена сеанса."));
        Justice.Desktop.ViewModels.Display.Timezone = session.Timezone;
        return new(
            session.User.Id,
            session.User.Login,
            session.User.Name,
            UserRole.Employee,
            AccountStatus.Active,
            session.User.DepartmentId,
            session.User.ManagerId)
        {
            Version = session.User.Version,
            Roles = session.User.Roles.Select(ApiResponseMapping.Role).ToArray(),
            RequirePasswordChange = session.RequirePasswordChange,
            AllowedDepartmentIds = session.User.AllowedDepartmentIds
        };
    }

    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        try
        {
            await transport.SendAsync<object>(HttpMethod.Post, "/api/v1/auth/logout", new
            {
            }, null, cancellationToken);
        }
        finally
        {
            tokens.Clear();
        }
    }

    public async Task ChangePasswordAsync(PasswordRequest request, CancellationToken cancellationToken)
    {
        await transport.SendAsync<object>(HttpMethod.Post, "/api/v1/auth/password", request, null, cancellationToken);
        tokens.Clear();
    }
}
