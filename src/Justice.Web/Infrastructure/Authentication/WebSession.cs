using System.Security.Claims;
using Justice.Contracts;
using Justice.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Infrastructure.Authentication;

public static class WebSession
{
    public const string Scheme = "web";
    internal const string VersionClaim = "session_version";
    internal const string SessionClaim = "session_id";
    public static Guid Actor(ClaimsPrincipal principal)
    {
        return Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : throw new JusticeException(401, "SESSION_INACTIVE", "Войдите снова.");
    }

    public static async Task<SessionDto> SignInAsync(HttpContext context, UserDto user, CancellationToken cancellationToken = default)
    {
        var session = await context.RequestServices.GetRequiredService<ApiSessions>().StartAsync(user, "WEB", cancellationToken);
        var db = context.RequestServices.GetRequiredService<JusticeDb>();
        var account = await db.Accounts.AsNoTracking().SingleAsync(x => x.Id == user.Id, cancellationToken);
        await context.SignInAsync(
            Scheme,
            Principal(account, Scheme, ApiSessions.Hash(session.AccessToken)),
            new AuthenticationProperties
            {
                IsPersistent = false,
                AllowRefresh = false,
                IssuedUtc = session.ExpiresAt.AddHours(-8),
                ExpiresUtc = session.ExpiresAt
            });
        return session;
    }

    public static async Task SignOutAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        var hash = context.User.FindFirstValue(SessionClaim);
        if (hash != null)
        {
            var db = context.RequestServices.GetRequiredService<JusticeDb>();
            var clock = context.RequestServices.GetRequiredService<TimeProvider>();
            await db.Set<ApiSession>().Where(x => x.TokenHash == hash && x.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), cancellationToken);
        }

        await context.SignOutAsync(Scheme);
    }

    internal static ClaimsPrincipal Principal(Account account, string scheme, string sessionId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new(ClaimTypes.Name, account.DisplayName),
            new(VersionClaim, account.SessionVersion.ToString()),
            new(SessionClaim, sessionId)
        };
        claims.AddRange(account.Roles.Select(r => new Claim(ClaimTypes.Role, r.ToString())));
        if (account.RequirePasswordChange)
        {
            claims.Add(new("password_change_required", "true"));
        }

        return new(new ClaimsIdentity(claims, scheme));
    }

    internal static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<JusticeDb>();
        var now = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        var hash = context.Principal?.FindFirstValue(SessionClaim);
        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(id, out var actor) && hash != null && await (
                from s in db.Set<ApiSession>()
                join u in db.Accounts on s.AccountId equals u.Id
                where s.TokenHash == hash && s.AccountId == actor && s.Client == "WEB" && s.ExpiresAt > now && s.RevokedAt == null && s.AccountVersion == u.SessionVersion && u.Status == AccountStatus.Active
                select s)
            .AnyAsync(context.HttpContext.RequestAborted))
        {
            return;
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(Scheme);
    }
}
