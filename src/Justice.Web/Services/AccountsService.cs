using System.Text.Json;
using System.Text.RegularExpressions;
using Justice.Contracts;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Justice.Web.Services;

public sealed class AccountsService(JusticeDb db, IPasswordHasher<Account> passwords, TimeProvider clock) : IAccounts, IAccess
{
    public async Task<Account> RequireAsync(Guid actor, CancellationToken ct, params UserRole[] roles)
    {
        var account = await ActiveAsync(actor, ct);
        if (account.RequirePasswordChange)
            throw new JusticeException(403, "PASSWORD_CHANGE_REQUIRED", "Сначала смените временный пароль.");
        if (roles.Length > 0 && !roles.Any(account.HasRole))
            throw new JusticeException(403, "ROLE_FORBIDDEN", "У вашей роли нет доступа к этому действию.");
        return account;
    }
    private async Task<Account> ActiveAsync(Guid id, CancellationToken ct)
    {
        var user = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return user is { Status: AccountStatus.Active } ? user
            : throw new JusticeException(401, "SESSION_INACTIVE", "Сеанс завершён. Войдите снова.");
    }
    public async Task<UserDto> SignInAsync(LoginRequest input, CancellationToken cancellationToken = default)
    {
        var login = (input.Login ?? "").Trim().ToLowerInvariant();
        var user = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Login == login, cancellationToken);
        if (user is not { Status: AccountStatus.Active } || input.Password is not { Length: >= 1 and <= 128 }
            || passwords.VerifyHashedPassword(user, user.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
            throw new JusticeException(401, "LOGIN_FAILED", "Вход недоступен. Проверьте логин, пароль и статус заявки.");
        return await DtoAsync(user, cancellationToken);
    }
    public async Task RegisterAsync(RegistrationRequest input, CancellationToken cancellationToken = default)
    {
        var login = Login(input.Login);
        var name = Required(input.DisplayName, 200, "name", "имя");
        ValidatePassword(input.Password);
        if (input.PasswordConfirmation != input.Password)
            throw Validation("passwordConfirmation", "Подтверждение пароля не совпадает.");
        var user = new Account { Id = Guid.NewGuid(), Login = login, DisplayName = name, Status = AccountStatus.Pending, Role = UserRole.Employee };
        user.PasswordHash = passwords.HashPassword(user, input.Password);
        db.Accounts.Add(user);
        await SaveAsync(cancellationToken);
    }
    internal async Task<UserDto> FindRegistrationAsync(string login, CancellationToken ct) => ToDto(await db.Accounts.AsNoTracking().SingleAsync(x => x.Login == Login(login), ct));
    public async Task<UserDto> CreateAsync(Guid actor, CreateAccountRequest input, CancellationToken ct = default)
    {
        await RequireAsync(actor, ct, UserRole.Administrator);
        await using var tx = await db.BeginUnitAsync(ct);
        await AccessLockAsync(ct);
        ValidatePassword(input.InitialPassword);
        var user = new Account { Id = Guid.NewGuid(), Login = Login(input.Login), DisplayName = Required(input.Name, 200, "name", "имя"), Status = AccountStatus.Active, RequirePasswordChange = true };
        await ValidateAccessAsync(user.Id, input.Roles, input.DepartmentId, input.ManagerId, input.AllowedDepartmentIds, ct);
        user.SetRoles(input.Roles);
        user.DepartmentId = input.DepartmentId;
        user.ManagerId = input.ManagerId;
        user.PasswordHash = passwords.HashPassword(user, input.InitialPassword);
        db.Accounts.Add(user);
        SetDepartments(user.Id, input.AllowedDepartmentIds);
        Audit(actor, user.Id, "Создана учётная запись", "Создание управляющей записи", null, ToDto(user, input.AllowedDepartmentIds));
        await SaveAsync(ct);
        await tx.CommitAsync(ct);
        return ToDto(user, input.AllowedDepartmentIds);
    }
    public async Task ChangePasswordAsync(Guid actor, PasswordRequest input, CancellationToken ct = default)
    {
        await using var tx = await db.BeginUnitAsync(ct);
        await AccessLockAsync(ct);
        var user = await db.Accounts.SingleOrDefaultAsync(x => x.Id == actor, ct)
            ?? throw new JusticeException(401, "SESSION_INACTIVE", "Сеанс завершён.");
        if (user.Status != AccountStatus.Active || passwords.VerifyHashedPassword(user, user.PasswordHash, input.OldPassword ?? "") == PasswordVerificationResult.Failed)
            throw Validation("oldPassword", "Текущий пароль неверен.");
        ValidatePassword(input.NewPassword);
        if (input.PasswordConfirmation != input.NewPassword)
            throw Validation("passwordConfirmation", "Подтверждение пароля не совпадает.");
        user.PasswordHash = passwords.HashPassword(user, input.NewPassword);
        user.RequirePasswordChange = false;
        user.Version++;
        user.SessionVersion++;
        await db.Set<ApiSession>().Where(x => x.AccountId == actor && x.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), ct);
        Audit(actor, user.Id, "Сменён пароль", null, null, null);
        await SaveAsync(ct);
        await tx.CommitAsync(ct);
    }
    public async Task<IReadOnlyList<UserDto>> ListAccountsAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Administrator);
        var users = await db.Accounts.AsNoTracking().OrderBy(x => x.DisplayName).ToListAsync(cancellationToken);
        var grants = await db.DepartmentAccess.AsNoTracking().ToListAsync(cancellationToken);
        return users.Select(x => ToDto(x, grants.Where(g => g.DirectorId == x.Id).Select(g => g.DepartmentId).ToArray())).ToArray();
    }
    public async Task<IReadOnlyList<DepartmentDto>> ListDepartmentsAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        var user = await RequireAsync(actor, cancellationToken, UserRole.Administrator, UserRole.Director);
        var q = db.Departments.AsNoTracking();
        if (!user.HasRole(UserRole.Administrator))
            q = q.Where(d => db.DepartmentAccess.Any(g => g.DirectorId == actor && g.DepartmentId == d.Id));
        return await q.OrderBy(x => x.Name).Select(x => new DepartmentDto(x.Id, x.Name)).ToListAsync(cancellationToken);
    }
    public async Task<IReadOnlyList<UserDto>> ListEmployeesAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Manager);
        return (await db.Accounts.AsNoTracking().Where(x => x.ManagerId == actor).OrderBy(x => x.DisplayName).ToListAsync(cancellationToken)).Select(x => ToDto(x)).ToArray();
    }
    public async Task UpdateAsync(Guid actor, Guid userId, UpdateAccountRequest input, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Administrator);
        await using var tx = await db.BeginUnitAsync(cancellationToken);
        await AccessLockAsync(cancellationToken);
        var user = await db.Accounts.SingleOrDefaultAsync(x => x.Id == userId, cancellationToken)
            ?? throw new JusticeException(404, "NOT_FOUND", "Учётная запись не найдена.");
        WorkflowRules.CheckVersion(user.Version, input.Version);
        if (!Enum.IsDefined(input.Status))
            throw Validation("status", "Неизвестный статус.");
        var reason = Required(input.Reason, 2000, "reason", "причину изменения");
        await ValidateAccessAsync(userId, input.Roles, input.DepartmentId, input.ManagerId, input.AllowedDepartmentIds, cancellationToken);
        if (user.Status == AccountStatus.Pending && input.Status == AccountStatus.Active &&
            (!input.Roles.Contains(UserRole.Employee) || input.ManagerId == null || input.DepartmentId == null))
            throw Validation("managerId", "При активации исполнителя укажите подразделение и менеджера.");
        if (user.HasRole(UserRole.Administrator) && (input.Status != AccountStatus.Active || !input.Roles.Contains(UserRole.Administrator)) &&
            !await db.Accounts.AnyAsync(x => x.Id != userId && x.Status == AccountStatus.Active && (x.RolesMask & 4) != 0, cancellationToken))
            throw new JusticeException(409, "LAST_ADMIN", "Нельзя отключить последнего активного администратора.");
        var previous = await DtoAsync(user, cancellationToken);
        var oldManager = user.ManagerId;
        user.Status = input.Status;
        user.SetRoles(input.Roles);
        user.DepartmentId = input.DepartmentId;
        user.ManagerId = input.ManagerId;
        user.AccessReason = reason;
        user.Version++;
        user.SessionVersion++;
        await db.DepartmentAccess.Where(x => x.DirectorId == userId).ExecuteDeleteAsync(cancellationToken);
        SetDepartments(userId, input.AllowedDepartmentIds);
        var affected = new HashSet<Guid> { userId };
        if (oldManager != user.ManagerId)
        {
            if (oldManager is { } old)
                affected.Add(old);
            if (user.ManagerId is { } next)
                affected.Add(next);
        }
        foreach (var id in affected.Where(x => x != userId))
            await db.Accounts.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.SessionVersion, x => x.SessionVersion + 1), cancellationToken);
        await db.Set<ApiSession>().Where(x => affected.Contains(x.AccountId) && x.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), cancellationToken);
        Audit(actor, user.Id, "Изменён доступ", reason, previous, ToDto(user, input.AllowedDepartmentIds));
        await SaveAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }
    private async Task ValidateAccessAsync(Guid id, UserRole[] roles, Guid? department, Guid? manager, Guid[] allowed, CancellationToken ct)
    {
        if (roles is not { Length: > 0 } || roles.Any(x => !Enum.IsDefined(x)) || roles.Distinct().Count() != roles.Length)
            throw Validation("roles", "Укажите неповторяющиеся роли.");
        if (roles.Any(x => x != UserRole.Administrator) && department == null)
            throw Validation("departmentId", "Для рабочей роли требуется подразделение.");
        if (department is { } dep && !await db.Departments.AnyAsync(x => x.Id == dep, ct))
            throw Validation("departmentId", "Подразделение не найдено.");
        if (manager is { } m && (m == id || !await db.Accounts.AnyAsync(x => x.Id == m && x.Status == AccountStatus.Active && (x.RolesMask & 2) != 0, ct)))
            throw Validation("managerId", "Выберите другого активного менеджера.");
        if (allowed.Distinct().Count() != allowed.Length || await db.Departments.CountAsync(x => allowed.Contains(x.Id), ct) != allowed.Length)
            throw Validation("allowedDepartmentIds", "Проверьте подразделения.");
        if (allowed.Length > 0 && !roles.Contains(UserRole.Director))
            throw Validation("allowedDepartmentIds", "Область подразделений относится к роли руководителя.");
    }
    private Task AccessLockAsync(CancellationToken ct) => db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(746501)", ct);
    private void SetDepartments(Guid id, Guid[] departments) => db.DepartmentAccess.AddRange(departments.Select(d => new DepartmentAccess { DirectorId = id, DepartmentId = d }));
    private void Audit(Guid actor, Guid id, string action, string? reason, object? before, object? after) => db.Audit.Add(new AuditEntry { ActorId = actor, OccurredAt = clock.GetUtcNow(), Area = "access", Action = action, Target = id.ToString("D"), Details = JsonSerializer.Serialize(new { reason, before, after }) });
    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { throw new JusticeException(409, "LOGIN_TAKEN", "Этот логин уже занят.", "login"); }
    }
    public async Task<IReadOnlyList<AuditDto>> AccessAuditAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Administrator);
        return await (from e in db.Audit.AsNoTracking() join u in db.Accounts on e.ActorId equals u.Id where e.Area == "access" orderby e.OccurredAt descending select new AuditDto(e.OccurredAt, u.DisplayName, e.Action, e.Target, e.Details)).ToListAsync(cancellationToken);
    }
    public async Task<UserDto> DtoAsync(Account user, CancellationToken ct = default) => ToDto(user, await db.DepartmentAccess.Where(x => x.DirectorId == user.Id).Select(x => x.DepartmentId).ToArrayAsync(ct));
    internal static UserDto ToDto(Account user, Guid[]? allowed = null) => new(user.Id, user.Login, user.DisplayName, user.Role, user.Status, user.DepartmentId, user.ManagerId) { Version = user.Version, Roles = user.Roles, AllowedDepartmentIds = allowed ?? [], RequirePasswordChange = user.RequirePasswordChange };
    internal static string Required(string? value, int maxLength, string field, string label)
    {
        var text = (value ?? "").Trim();
        if (text.Length < 1 || text.Length > maxLength || text.Contains('\0'))
            throw Validation(field, $"Укажите {label} длиной от 1 до {maxLength} символов.");
        return text;
    }
    internal static string Login(string? value)
    {
        var login = (value ?? "").Trim().ToLowerInvariant();
        if (!Regex.IsMatch(login, @"\A[a-z0-9._-]{3,64}\z"))
            throw Validation("login", "Логин: 3–64 латинских буквы, цифры, точка, дефис или подчёркивание.");
        return login;
    }
    internal static void ValidatePassword(string? value)
    {
        if (value is not { Length: >= 12 and <= 128 })
            throw Validation("password", "Пароль должен содержать от 12 до 128 символов.");
    }
    internal static JusticeException Validation(string field, string message) => new(400, "VALIDATION", message, field);
}
