using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Application.Common;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Justice.Web.Application.Accounts;

public sealed class AccountsService(JusticeDb db, IPasswordHasher<Account> passwords, TimeProvider clock) : IAccounts, IAccess
{
    public async Task<Account> RequireAsync(Guid actor, CancellationToken cancellationToken, params UserRole[] roles)
    {
        var account = await ActiveAsync(actor, cancellationToken);
        if (account.RequirePasswordChange)
        {
            throw new JusticeException(403, "PASSWORD_CHANGE_REQUIRED", "Сначала смените временный пароль.");
        }

        if (roles.Length > 0 && !roles.Any(account.HasRole))
        {
            throw new JusticeException(403, "ROLE_FORBIDDEN", "У вашей роли нет доступа к этому действию.");
        }

        return account;
    }

    private async Task<Account> ActiveAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        return user is { Status: AccountStatus.Active } ? user : throw new JusticeException(401, "SESSION_INACTIVE", "Сеанс завершён. Войдите снова.");
    }

    public async Task<UserDto> SignInAsync(LoginRequest input, CancellationToken cancellationToken = default)
    {
        var login = (input.Login ?? "").Trim().ToLowerInvariant();
        var user = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Login == login, cancellationToken);
        if (user is not { Status: AccountStatus.Active } || input.Password is not { Length: >= 1 and <= 128 } || passwords.VerifyHashedPassword(user, user.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
        {
            throw new JusticeException(401, "LOGIN_FAILED", "Вход недоступен. Проверьте логин, пароль и статус заявки.");
        }

        return await DtoAsync(user, cancellationToken);
    }

    public async Task RegisterAsync(RegistrationRequest input, CancellationToken cancellationToken = default)
    {
        var login = InputValidation.NormalizeLogin(input.Login);
        var name = InputValidation.RequiredText(input.DisplayName, 200, "name", "имя");
        InputValidation.Password(input.Password);
        if (input.PasswordConfirmation != input.Password)
        {
            throw InputValidation.Error("passwordConfirmation", "Подтверждение пароля не совпадает.");
        }

        var user = new Account
        {
            Id = Guid.NewGuid(),
            Login = login,
            DisplayName = name,
            Status = AccountStatus.Pending,
            Role = UserRole.Employee
        };
        user.PasswordHash = passwords.HashPassword(user, input.Password);
        db.Accounts.Add(user);
        await SaveAsync(cancellationToken);
    }

    internal async Task<UserDto> FindRegistrationAsync(string login, CancellationToken cancellationToken)
    {
        return AccountMapping.ToDto(await db.Accounts.AsNoTracking().SingleAsync(x => x.Login == InputValidation.NormalizeLogin(login), cancellationToken));
    }

    public async Task<UserDto> CreateAsync(Guid actor, CreateAccountRequest input, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Administrator);
        await using var tx = await db.BeginUnitAsync(cancellationToken);
        await AccessLockAsync(cancellationToken);
        InputValidation.Password(input.InitialPassword);
        var user = new Account
        {
            Id = Guid.NewGuid(),
            Login = InputValidation.NormalizeLogin(input.Login),
            DisplayName = InputValidation.RequiredText(input.Name, 200, "name", "имя"),
            Status = AccountStatus.Active,
            RequirePasswordChange = true
        };
        await ValidateAccessAsync(
            user.Id,
            input.Roles,
            input.DepartmentId,
            input.ManagerId,
            input.AllowedDepartmentIds,
            cancellationToken);
        user.SetRoles(input.Roles);
        user.DepartmentId = input.DepartmentId;
        user.ManagerId = input.ManagerId;
        user.PasswordHash = passwords.HashPassword(user, input.InitialPassword);
        db.Accounts.Add(user);
        SetDepartments(user.Id, input.AllowedDepartmentIds);
        Audit(
            actor,
            user.Id,
            "Создана учётная запись",
            "Создание управляющей записи",
            null,
            AccountMapping.ToDto(user, input.AllowedDepartmentIds));
        await SaveAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return AccountMapping.ToDto(user, input.AllowedDepartmentIds);
    }

    public async Task ChangePasswordAsync(Guid actor, PasswordRequest input, CancellationToken cancellationToken = default)
    {
        await using var tx = await db.BeginUnitAsync(cancellationToken);
        await AccessLockAsync(cancellationToken);
        var user = await db.Accounts.SingleOrDefaultAsync(x => x.Id == actor, cancellationToken) ?? throw new JusticeException(401, "SESSION_INACTIVE", "Сеанс завершён.");
        if (user.Status != AccountStatus.Active || passwords.VerifyHashedPassword(user, user.PasswordHash, input.OldPassword ?? "") == PasswordVerificationResult.Failed)
        {
            throw InputValidation.Error("oldPassword", "Текущий пароль неверен.");
        }

        InputValidation.Password(input.NewPassword);
        if (input.PasswordConfirmation != input.NewPassword)
        {
            throw InputValidation.Error("passwordConfirmation", "Подтверждение пароля не совпадает.");
        }

        user.PasswordHash = passwords.HashPassword(user, input.NewPassword);
        user.RequirePasswordChange = false;
        user.Version++;
        user.SessionVersion++;
        await db.Set<ApiSession>().Where(x => x.AccountId == actor && x.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), cancellationToken);
        Audit(actor, user.Id, "Сменён пароль", null, null, null);
        await SaveAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UserDto>> ListAccountsAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Administrator);
        var users = await db.Accounts.AsNoTracking().OrderBy(x => x.DisplayName).ToListAsync(cancellationToken);
        var grants = await db.DepartmentAccess.AsNoTracking().ToListAsync(cancellationToken);
        return users.Select(x => AccountMapping.ToDto(x, grants.Where(g => g.DirectorId == x.Id).Select(g => g.DepartmentId).ToArray())).ToArray();
    }

    public async Task<IReadOnlyList<DepartmentDto>> ListDepartmentsAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        var user = await RequireAsync(actor, cancellationToken, UserRole.Administrator, UserRole.Director);
        var q = db.Departments.AsNoTracking();
        if (!user.HasRole(UserRole.Administrator))
        {
            q = q.Where(d => db.DepartmentAccess.Any(g => g.DirectorId == actor && g.DepartmentId == d.Id));
        }

        return await q.OrderBy(x => x.Name).Select(x => new DepartmentDto(x.Id, x.Name)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UserDto>> ListEmployeesAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Manager);
        return (await db.Accounts.AsNoTracking().Where(x => x.ManagerId == actor).OrderBy(x => x.DisplayName).ToListAsync(cancellationToken))
        .Select(x => AccountMapping.ToDto(x)).ToArray();
    }

    public async Task UpdateAsync(
        Guid actor,
        Guid userId,
        UpdateAccountRequest input,
        CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Administrator);
        await using var tx = await db.BeginUnitAsync(cancellationToken);
        await AccessLockAsync(cancellationToken);
        var user = await db.Accounts.SingleOrDefaultAsync(x => x.Id == userId, cancellationToken) ?? throw new JusticeException(404, "NOT_FOUND", "Учётная запись не найдена.");
        WorkflowRules.CheckVersion(user.Version, input.Version);
        if (!Enum.IsDefined(input.Status))
        {
            throw InputValidation.Error("status", "Неизвестный статус.");
        }

        var reason = InputValidation.RequiredText(input.Reason, 2000, "reason", "причину изменения");
        await ValidateAccessAsync(
            userId,
            input.Roles,
            input.DepartmentId,
            input.ManagerId,
            input.AllowedDepartmentIds,
            cancellationToken);
        if (user.Status == AccountStatus.Pending && input.Status == AccountStatus.Active && (!input.Roles.Contains(UserRole.Employee) || input.ManagerId == null || input.DepartmentId == null))
        {
            throw InputValidation.Error("managerId", "При активации исполнителя укажите подразделение и менеджера.");
        }

        if (user.HasRole(UserRole.Administrator) && (input.Status != AccountStatus.Active || !input.Roles.Contains(UserRole.Administrator)) && !await db.Accounts.AnyAsync(x => x.Id != userId && x.Status == AccountStatus.Active && (x.RolesMask & 4) != 0, cancellationToken))
        {
            throw new JusticeException(409, "LAST_ADMIN", "Нельзя отключить последнего активного администратора.");
        }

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
        var affected = new HashSet<Guid>
        {
            userId
        };
        if (oldManager != user.ManagerId)
        {
            if (oldManager is { } old)
            {
                affected.Add(old);
            }

            if (user.ManagerId is { } next)
            {
                affected.Add(next);
            }
        }

        foreach (var id in affected.Where(x => x != userId))
        {
            await db.Accounts.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.SessionVersion, x => x.SessionVersion + 1), cancellationToken);
        }

        await db.Set<ApiSession>().Where(x => affected.Contains(x.AccountId) && x.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), cancellationToken);
        Audit(
            actor,
            user.Id,
            "Изменён доступ",
            reason,
            previous,
            AccountMapping.ToDto(user, input.AllowedDepartmentIds));
        await SaveAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    private async Task ValidateAccessAsync(
        Guid id,
        UserRole[] roles,
        Guid? department,
        Guid? manager,
        Guid[] allowed,
        CancellationToken cancellationToken)
    {
        if (roles is not { Length: > 0 } || roles.Any(x => !Enum.IsDefined(x)) || roles.Distinct().Count() != roles.Length)
        {
            throw InputValidation.Error("roles", "Укажите неповторяющиеся роли.");
        }

        if (roles.Any(x => x != UserRole.Administrator) && department == null)
        {
            throw InputValidation.Error("departmentId", "Для рабочей роли требуется подразделение.");
        }

        if (department is { } dep && !await db.Departments.AnyAsync(x => x.Id == dep, cancellationToken))
        {
            throw InputValidation.Error("departmentId", "Подразделение не найдено.");
        }

        if (manager is { } m && (m == id || !await db.Accounts.AnyAsync(x => x.Id == m && x.Status == AccountStatus.Active && (x.RolesMask & 2) != 0, cancellationToken)))
        {
            throw InputValidation.Error("managerId", "Выберите другого активного менеджера.");
        }

        if (allowed.Distinct().Count() != allowed.Length || await db.Departments.CountAsync(x => allowed.Contains(x.Id), cancellationToken) != allowed.Length)
        {
            throw InputValidation.Error("allowedDepartmentIds", "Проверьте подразделения.");
        }

        if (allowed.Length > 0 && !roles.Contains(UserRole.Director))
        {
            throw InputValidation.Error("allowedDepartmentIds", "Область подразделений относится к роли руководителя.");
        }
    }

    private Task AccessLockAsync(CancellationToken cancellationToken)
    {
        return db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(746501)", cancellationToken);
    }

    private void SetDepartments(Guid id, Guid[] departments)
    {
        db.DepartmentAccess.AddRange(departments.Select(d => new DepartmentAccess
        {
            DirectorId = id,
            DepartmentId = d
        }));
    }

    private void Audit(Guid actor, Guid id, string action, string? reason, object? before, object? after)
    {
        db.Audit.Add(new AuditEntry
        {
            ActorId = actor,
            OccurredAt = clock.GetUtcNow(),
            Area = "access",
            Action = action,
            Target = id.ToString("D"),
            Details = JsonSerializer.Serialize(new
            {
                reason,
                before,
                after
            })
        });
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new JusticeException(409, "LOGIN_TAKEN", "Этот логин уже занят.", "login");
        }
    }

    public async Task<IReadOnlyList<AuditDto>> AccessAuditAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, cancellationToken, UserRole.Administrator);
        return await (
            from e in db.Audit.AsNoTracking()
            join u in db.Accounts on e.ActorId equals u.Id
            where e.Area == "access"
            orderby e.OccurredAt descending
            select new AuditDto(e.OccurredAt, u.DisplayName, e.Action, e.Target, e.Details))
        .ToListAsync(cancellationToken);
    }

    public async Task<UserDto> DtoAsync(Account user, CancellationToken cancellationToken = default)
    {
        return AccountMapping.ToDto(user, await db.DepartmentAccess.Where(x => x.DirectorId == user.Id).Select(x => x.DepartmentId).ToArrayAsync(cancellationToken));
    }
}
