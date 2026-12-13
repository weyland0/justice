using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Justice.Contracts;
using Justice.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
namespace Justice.Web.Services;

public sealed class ApiSessions(JusticeDb db, TimeProvider clock, CompanyTime companyTime)
{
    internal const string Scheme = "api";
    public Task<SessionDto> StartAsync(UserDto user, CancellationToken ct) => StartAsync(user, "DESKTOP", ct);
    public async Task<SessionDto> StartAsync(UserDto user, string client, CancellationToken ct)
    {
        await using var tx = await db.BeginUnitAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock_shared(746501)", ct);
        var account = await db.Accounts.AsNoTracking().SingleAsync(x => x.Id == user.Id, ct);
        if (account.Version != user.Version)
            throw new JusticeException(401, "SESSION_INACTIVE", "Данные входа изменились. Войдите снова.");
        if (account.Status != AccountStatus.Active)
            throw new JusticeException(401, "SESSION_INACTIVE", "Вход недоступен.");
        if (client == "DESKTOP" && !account.HasRole(UserRole.Employee))
            throw new JusticeException(403, "ROLE_FORBIDDEN", "Windows-клиент предназначен исполнителю.");
        if (client == "WEB" && !account.Roles.Any(x => x != UserRole.Employee))
            throw new JusticeException(403, "ROLE_FORBIDDEN", "Используйте Windows-клиент.");
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var now = clock.GetUtcNow();
        var end = now.AddHours(8);
        db.Set<ApiSession>().Add(new ApiSession { TokenHash = Hash(token), AccountId = user.Id, AccountVersion = account.SessionVersion, CreatedAt = now, ExpiresAt = end, Client = client });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(user, token)
        {
            ExpiresAt = end,
            Timezone = companyTime.Zone.Id
        };
    }
    public async Task<Account?> FindAsync(string token, CancellationToken ct) =>
        (await FindSessionAsync(token, ct))?.Account;
    public async Task<(Account Account, ApiSession Session)?> FindSessionAsync(string token, CancellationToken ct)
    {
        var hash = Hash(token);
        var now = clock.GetUtcNow();
        var pair = await (from s in db.Set<ApiSession>().AsNoTracking()
                          join u in db.Accounts.AsNoTracking() on s.AccountId equals u.Id
                          where s.TokenHash == hash && s.ExpiresAt > now && s.RevokedAt == null && s.AccountVersion == u.SessionVersion && u.Status == AccountStatus.Active
                          select new
                          {
                              Account = u,
                              Session = s
                          }).SingleOrDefaultAsync(ct);
        return pair == null ? null : (pair.Account, pair.Session);
    }
    public Task EndAsync(string token, CancellationToken ct) => db.Set<ApiSession>().Where(s => s.TokenHash == Hash(token) && s.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), ct);
    internal static string? ReadToken(HttpRequest r)
    {
        var h = r.Headers.Authorization.ToString();
        if (!h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return null;
        var token = h[7..];
        return token.Length == 64 && token.All(Uri.IsHexDigit) ? token : null;
    }
    internal static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}
public sealed class ApiAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, ApiSessions sessions) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = ApiSessions.ReadToken(Request);
        if (token == null)
            return AuthenticateResult.NoResult();
        var pair = await sessions.FindSessionAsync(token, Context.RequestAborted);
        return pair == null || pair.Value.Session.Client != "DESKTOP" ? AuthenticateResult.Fail("Invalid session") : AuthenticateResult.Success(new AuthenticationTicket(WebSession.Principal(pair.Value.Account, Scheme.Name, ApiSessions.Hash(token)), Scheme.Name));
    }
}
