using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Justice.Contracts;
using Justice.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Justice.Web.Services;

public sealed class ApiSessions(JusticeDb db, TimeProvider clock)
{
    internal const string Scheme = "api";

    public async Task<SessionDto> StartAsync(UserDto user, CancellationToken cancellationToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleAsync(item => item.Id == user.Id, cancellationToken);
        if (account.Status != AccountStatus.Active || account.Role != UserRole.Employee)
            throw new JusticeException(403, "employee_required", "В приложение Windows может войти активный исполнитель.");

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        db.Set<ApiSession>().Add(new ApiSession
        {
            TokenHash = Hash(token), AccountId = account.Id, AccountVersion = account.SessionVersion,
            ExpiresAt = clock.GetUtcNow().AddHours(8)
        });
        await db.SaveChangesAsync(cancellationToken);
        return new SessionDto(AccountsService.ToDto(account), token);
    }

    public async Task<Account?> FindAsync(string token, CancellationToken cancellationToken)
    {
        var hash = Hash(token);
        var now = clock.GetUtcNow();
        return await (from session in db.Set<ApiSession>().AsNoTracking()
                      join user in db.Accounts.AsNoTracking() on session.AccountId equals user.Id
                      where session.TokenHash == hash && session.ExpiresAt > now &&
                        session.AccountVersion == user.SessionVersion &&
                        user.Status == AccountStatus.Active && user.Role == UserRole.Employee
                      select user).SingleOrDefaultAsync(cancellationToken);
    }

    public Task EndAsync(string token, CancellationToken cancellationToken)
    {
        var hash = Hash(token);
        return db.Set<ApiSession>().Where(session => session.TokenHash == hash).ExecuteDeleteAsync(cancellationToken);
    }

    internal static string? ReadToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return null;
        var token = header[7..];
        return token.Length == 64 && token.All(Uri.IsHexDigit) ? token : null;
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}

public sealed class ApiAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, ApiSessions sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = ApiSessions.ReadToken(Request);
        if (token is null)
            return AuthenticateResult.NoResult();
        var account = await sessions.FindAsync(token, Context.RequestAborted);
        return account is null
            ? AuthenticateResult.Fail("Invalid session.")
            : AuthenticateResult.Success(new AuthenticationTicket(WebSession.Principal(account, Scheme.Name), Scheme.Name));
    }
}
