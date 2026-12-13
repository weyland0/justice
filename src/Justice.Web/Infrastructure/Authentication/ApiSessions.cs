using System.Security.Cryptography;
using System.Text;
using Justice.Contracts;
using Justice.Web.Data;
using Justice.Web.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Infrastructure.Authentication;

public sealed class ApiSessions(JusticeDb db, TimeProvider clock, CompanyTime companyTime)
{
    internal const string Scheme = "api";
    public Task<SessionDto> StartAsync(UserDto user, CancellationToken cancellationToken)
    {
        return StartAsync(user, "DESKTOP", cancellationToken);
    }

    public async Task<SessionDto> StartAsync(UserDto user, string client, CancellationToken cancellationToken)
    {
        await using var tx = await db.BeginUnitAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock_shared(746501)", cancellationToken);
        var account = await db.Accounts.AsNoTracking().SingleAsync(x => x.Id == user.Id, cancellationToken);
        if (account.Version != user.Version)
        {
            throw new JusticeException(401, "SESSION_INACTIVE", "Данные входа изменились. Войдите снова.");
        }

        if (account.Status != AccountStatus.Active)
        {
            throw new JusticeException(401, "SESSION_INACTIVE", "Вход недоступен.");
        }

        if (client == "DESKTOP" && !account.HasRole(UserRole.Employee))
        {
            throw new JusticeException(403, "ROLE_FORBIDDEN", "Windows-клиент предназначен исполнителю.");
        }

        if (client == "WEB" && !account.Roles.Any(x => x != UserRole.Employee))
        {
            throw new JusticeException(403, "ROLE_FORBIDDEN", "Используйте Windows-клиент.");
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var now = clock.GetUtcNow();
        var end = now.AddHours(8);
        db.Set<ApiSession>().Add(new ApiSession
        {
            TokenHash = Hash(token),
            AccountId = user.Id,
            AccountVersion = account.SessionVersion,
            CreatedAt = now,
            ExpiresAt = end,
            Client = client
        });
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return new(user, token)
        {
            ExpiresAt = end,
            Timezone = companyTime.Zone.Id
        };
    }

    public async Task<Account?> FindAsync(string token, CancellationToken cancellationToken)
    {
        return (await FindSessionAsync(token, cancellationToken))?.Account;
    }

    public async Task<(Account Account, ApiSession Session)?> FindSessionAsync(string token, CancellationToken cancellationToken)
    {
        var hash = Hash(token);
        var now = clock.GetUtcNow();
        var pair = await (
            from s in db.Set<ApiSession>().AsNoTracking()
            join u in db.Accounts.AsNoTracking() on s.AccountId equals u.Id
            where s.TokenHash == hash && s.ExpiresAt > now && s.RevokedAt == null && s.AccountVersion == u.SessionVersion && u.Status == AccountStatus.Active
            select new
            {
                Account = u,
                Session = s
            }

        )
        .SingleOrDefaultAsync(cancellationToken);
        return pair == null ? null : (pair.Account, pair.Session);
    }

    public Task EndAsync(string token, CancellationToken cancellationToken)
    {
        return db.Set<ApiSession>().Where(s => s.TokenHash == Hash(token) && s.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), cancellationToken);
    }

    internal static string? ReadToken(HttpRequest r)
    {
        var h = r.Headers.Authorization.ToString();
        if (!h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var token = h[7..];
        return token.Length == 64 && token.All(Uri.IsHexDigit) ? token : null;
    }

    internal static string Hash(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
    }
}
