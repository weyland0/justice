using System.Security.Claims;
using Justice.Contracts;
using Justice.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Services;

public static class WebSession
{
    public const string Scheme = "web";
    internal const string VersionClaim = "session_version";

    public static Guid Actor(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id : throw new JusticeException(401, "session_inactive", "Сеанс завершён. Войдите снова.");

    public static async Task SignInAsync(HttpContext context, UserDto user, CancellationToken cancellationToken = default)
    {
        if (user.Role == UserRole.Employee)
            throw new JusticeException(403, "web_role_required", "Используйте приложение Justice для Windows.");

        var db = context.RequestServices.GetRequiredService<JusticeDb>();
        var account = await db.Accounts.AsNoTracking().SingleAsync(item => item.Id == user.Id, cancellationToken);
        if (account.Status != AccountStatus.Active || account.Role != user.Role)
            throw new JusticeException(401, "session_inactive", "Права изменились. Войдите снова.");
        await context.SignInAsync(Scheme, Principal(account, Scheme));
    }

    public static Task SignOutAsync(HttpContext context, CancellationToken cancellationToken = default) =>
        context.SignOutAsync(Scheme);

    internal static ClaimsPrincipal Principal(Account account, string scheme) =>
        new(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new Claim(ClaimTypes.Name, account.DisplayName),
            new Claim(ClaimTypes.Role, account.Role.ToString()),
            new Claim(VersionClaim, account.SessionVersion.ToString(System.Globalization.CultureInfo.InvariantCulture))
        ], scheme));

    internal static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        var db = context.HttpContext.RequestServices.GetRequiredService<JusticeDb>();
        var id = principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var version = principal?.FindFirstValue(VersionClaim);
        if (Guid.TryParse(id, out var actor) && long.TryParse(version, out var sessionVersion) &&
            await db.Accounts.AsNoTracking().AnyAsync(user => user.Id == actor &&
                user.Status == AccountStatus.Active && user.SessionVersion == sessionVersion,
                context.HttpContext.RequestAborted))
            return;

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(Scheme);
    }
}
