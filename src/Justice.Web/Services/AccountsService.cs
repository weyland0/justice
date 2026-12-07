using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Justice.Web.Services;

public sealed class AccountsService(
    JusticeDb db, IPasswordHasher<Account> passwords, TimeProvider clock) : IAccounts, IAccess
{
    public async Task<Account> RequireAsync(Guid actor, CancellationToken cancellationToken, params UserRole[] roles)
    {
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(user => user.Id == actor, cancellationToken);
        if (account is not { Status: AccountStatus.Active })
            throw new JusticeException(401, "session_inactive", "Сеанс завершён. Войдите снова.");
        if (roles.Length > 0 && !roles.Contains(account.Role))
            throw new JusticeException(403, "role_forbidden", "У вашей роли нет доступа к этому действию.");
        return account;
    }

    public async Task<UserDto> SignInAsync(LoginRequest input, CancellationToken cancellationToken = default)
    {
        var login = (input.Login ?? "").Trim().ToLowerInvariant();
        if (login.Length is < 1 or > 100 || login.Contains('\0') || input.Password is not { Length: > 0 and <= 200 })
            throw InvalidCredentials();

        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(user => user.Login == login, cancellationToken);
        if (account is not { Status: AccountStatus.Active } ||
            passwords.VerifyHashedPassword(account, account.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
            throw InvalidCredentials();
        return ToDto(account);
    }

    public async Task RegisterAsync(RegistrationRequest input, CancellationToken cancellationToken = default)
    {
        var login = Required(input.Login, 100, "login", "логин").ToLowerInvariant();
        var name = Required(input.DisplayName, 200, "displayName", "имя");
        if (input.Password is not { Length: >= 8 and <= 200 })
            throw Validation("password", "Пароль должен содержать от 8 до 200 символов.");

        var account = new Account
        {
            Id = Guid.NewGuid(), Login = login, DisplayName = name,
            Role = UserRole.Employee, Status = AccountStatus.Pending
        };
        account.PasswordHash = passwords.HashPassword(account, input.Password);
        db.Accounts.Add(account);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new JusticeException(409, "login_taken", "Этот логин уже занят.", "login");
        }
    }

    public async Task<IReadOnlyList<UserDto>> ListAccountsAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Administrator);
        return (await db.Accounts.AsNoTracking().OrderBy(user => user.DisplayName)
            .ToListAsync(cancellationToken)).ConvertAll(ToDto);
    }

    public async Task<IReadOnlyList<DepartmentDto>> ListDepartmentsAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        var user = await RequireAsync(actor, cancellationToken, UserRole.Administrator, UserRole.Director);
        var query = db.Departments.AsNoTracking();
        if (user.Role == UserRole.Director)
            query = query.Where(department => department.Id == user.DepartmentId ||
                db.DepartmentAccess.Any(grant => grant.DirectorId == user.Id && grant.DepartmentId == department.Id));
        return await query.OrderBy(department => department.Name)
            .Select(department => new DepartmentDto(department.Id, department.Name)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UserDto>> ListEmployeesAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Manager);
        return (await db.Accounts.AsNoTracking().Where(user => user.ManagerId == actor && user.Role == UserRole.Employee)
            .OrderBy(user => user.DisplayName).ToListAsync(cancellationToken)).ConvertAll(ToDto);
    }

    public async Task UpdateAsync(Guid actor, Guid userId, UpdateAccountRequest input, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Administrator);
        var account = await db.Accounts.FindAsync([userId], cancellationToken)
            ?? throw new JusticeException(404, "account_not_found", "Учётная запись не найдена.");

        if (!Enum.IsDefined(input.Role) || !Enum.IsDefined(input.Status))
            throw Validation("role", "Укажите допустимую роль и статус.");
        if (input.DepartmentId is { } department &&
            !await db.Departments.AnyAsync(item => item.Id == department, cancellationToken))
            throw Validation("departmentId", "Подразделение не найдено.");
        var managerId = input.Role == UserRole.Employee ? input.ManagerId : null;
        if (managerId is { } manager && (manager == userId ||
            !await db.Accounts.AnyAsync(user => user.Id == manager && user.Role == UserRole.Manager
                && user.Status == AccountStatus.Active, cancellationToken)))
            throw Validation("managerId", "Выберите активного менеджера.");

        var before = ToDto(account);
        account.Status = input.Status;
        account.Role = input.Role;
        account.DepartmentId = input.DepartmentId;
        account.ManagerId = managerId;
        if (before == ToDto(account))
            return;

        account.SessionVersion++;
        db.Audit.Add(new AuditEntry
        {
            ActorId = actor, OccurredAt = clock.GetUtcNow(), Area = "access",
            Action = before.Status == AccountStatus.Pending && account.Status == AccountStatus.Active
                ? "Подтверждена регистрация" : "Изменён доступ",
            Target = account.DisplayName,
            Details = JsonSerializer.Serialize(new { before, after = ToDto(account) })
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AuditDto>> AccessAuditAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Administrator);
        return await (from entry in db.Audit.AsNoTracking()
                      join user in db.Accounts on entry.ActorId equals user.Id
                      where entry.Area == "access"
                      orderby entry.OccurredAt descending
                      select new AuditDto(entry.OccurredAt, user.DisplayName, entry.Action, entry.Target, entry.Details))
            .ToListAsync(cancellationToken);
    }

    internal static UserDto ToDto(Account account) => new(account.Id, account.Login, account.DisplayName,
        account.Role, account.Status, account.DepartmentId, account.ManagerId);

    internal static string Required(string? value, int maxLength, string field, string label)
    {
        var text = (value ?? "").Trim();
        if (text.Length < 1 || text.Length > maxLength || text.Contains('\0'))
            throw Validation(field, $"Укажите {label} длиной от 1 до {maxLength} символов.");
        return text;
    }

    internal static JusticeException Validation(string field, string message) => new(400, "validation", message, field);
    private static JusticeException InvalidCredentials() => new(401, "login_failed", "Вход недоступен. Проверьте логин, пароль и статус заявки.");
}
