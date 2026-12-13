using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Services;

public sealed partial class ManagementService
{
    public async Task<StatisticsDto> StatisticsAsync(Guid actor, PeriodQuery input, CancellationToken cancellationToken = default)
    {
        ValidatePeriod(input.From, input.To);
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager, UserRole.Director);
        var employees = await ScopeAsync(user, input, cancellationToken);
        return await ReadStatisticsAsync(employees, input, cancellationToken);
    }

    public async Task<IReadOnlyList<PaymentDto>> ListPaymentsAsync(Guid actor, PeriodQuery input,
        CancellationToken cancellationToken = default)
    {
        ValidatePeriod(input.From, input.To);
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager, UserRole.Director);
        var employees = user.HasRole(UserRole.Director) && input.DepartmentId == null
            ? db.Accounts.AsNoTracking().Where(x => db.DepartmentAccess.Any(g => g.DirectorId == actor && g.DepartmentId == x.DepartmentId))
            : await ScopeAsync(user, input, cancellationToken);
        return (await db.Set<Payment>().AsNoTracking()
            .Where(payment => employees.Any(employee => employee.Id == payment.EmployeeId)
                && payment.From >= input.From && payment.To <= input.To)
            .Include(payment => payment.Employee).Include(payment => payment.Revisions)
            .OrderByDescending(payment => payment.From).ThenBy(payment => payment.Employee.DisplayName)
            .ToListAsync(cancellationToken)).ConvertAll(ToPayment);
    }

    public async Task<PaymentDto> SavePaymentAsync(Guid actor, SavePaymentRequest input,
        CancellationToken cancellationToken = default)
    {
        ValidatePeriod(input.From, input.To);
        if (input.RequestId == Guid.Empty)
            throw AccountsService.Validation("requestId", "Укажите идентификатор запроса.");
        ValidateAmount(input.Salary, "salary");
        if (input.Bonus is { } bonus)
            ValidateAmount(bonus, "bonus");
        var reason = AccountsService.Required(input.Reason, 2000, "reason", "обоснование");

        await using var transaction = await db.BeginUnitAsync(cancellationToken);
        var manager = await access.RequireAsync(actor, cancellationToken, UserRole.Manager);
        const string operation = "payment.save";
        var requestLock = $"payment:{actor:D}:{input.RequestId:D}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({requestLock}, 0))", cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT \"Id\" FROM \"Accounts\" WHERE \"Id\" = {input.EmployeeId} FOR UPDATE", cancellationToken);
        var period = new PeriodQuery(input.From, input.To, input.EmployeeId);
        if (!await db.Accounts.AnyAsync(x => x.Id == input.EmployeeId && x.ManagerId == actor, cancellationToken))
            throw new JusticeException(404, "NOT_FOUND", "Сотрудник недоступен менеджеру.");
        var employees = db.Accounts.AsNoTracking().Where(x => x.Id == input.EmployeeId && x.ManagerId == actor);
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));
        var receipt = await db.RequestReceipts.FindAsync([actor, operation, input.RequestId], cancellationToken);
        if (receipt is not null)
        {
            if (receipt.Fingerprint != fingerprint)
                throw new JusticeException(409, "IDEMPOTENCY_CONFLICT", "Этот идентификатор уже использован для другого запроса.");
            return JsonSerializer.Deserialize<PaymentDto>(receipt.Response)!;
        }

        var payment = await db.Set<Payment>().Include(item => item.Employee).Include(item => item.Revisions)
            .SingleOrDefaultAsync(item => item.EmployeeId == input.EmployeeId &&
                item.From == input.From && item.To == input.To, cancellationToken);
        if (payment?.Version != input.Version)
            throw new JusticeException(409, "VERSION_CONFLICT", "Решение изменилось. Обновите данные и повторите действие.");
        if (payment is null)
        {
            if (await db.Set<Payment>().AnyAsync(p => p.EmployeeId == input.EmployeeId && p.From < input.To && input.From < p.To, cancellationToken))
                throw new JusticeException(409, "PERIOD_OVERLAP", "Период пересекается с существующим решением.");
            payment = new Payment
            {
                Id = Guid.NewGuid(),
                EmployeeId = input.EmployeeId,
                Employee = (await db.Accounts.FindAsync([input.EmployeeId], cancellationToken))!,
                From = input.From,
                To = input.To
            };
            db.Add(payment);
        }

        var snapshot = await ReadStatisticsAsync(employees, period, cancellationToken);
        if (snapshot.Revision != input.StatisticsRevision)
            throw new JusticeException(409, "STATS_CHANGED", "Статистика изменилась. Обновите её и подтвердите суммы повторно.");
        var prior = payment.Version > 0 ? ToPayment(payment).Current : null;
        payment.Version++;
        var revision = new PaymentRevision
        {
            PaymentId = payment.Id,
            Version = payment.Version,
            Salary = input.Salary,
            Bonus = input.Bonus,
            Reason = reason,
            SavedAt = clock.GetUtcNow(),
            AuthorId = actor,
            AuthorName = manager.DisplayName,
            StatisticsJson = JsonSerializer.Serialize(snapshot)
        };
        payment.Revisions.Add(revision);
        db.Add(revision);

        AddManagementAudit(actor, "Сохранено решение об оплате", payment.Id.ToString(), JsonSerializer.Serialize(new
        {
            before = prior,
            after = new
            {
                payment.Version,
                input.Salary,
                input.Bonus,
                reason,
                statisticsRevision = snapshot.Revision
            }
        }));
        var result = ToPayment(payment);
        db.RequestReceipts.Add(new RequestReceipt
        {
            ActorId = actor,
            Operation = operation,
            RequestId = input.RequestId,
            Fingerprint = fingerprint,
            Response = JsonSerializer.Serialize(result)
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<IQueryable<Account>> ScopeAsync(Account actor, PeriodQuery input, CancellationToken ct)
    {
        IQueryable<Account> employees = db.Accounts.AsNoTracking().Where(user => user.DepartmentId != null || db.Set<WorkTask>().Any(t => t.EmployeeId == user.Id));
        employees = input.DepartmentId.HasValue
            ? employees.Where(user => (actor.RolesMask & 8) != 0 && db.DepartmentAccess.Any(g => g.DirectorId == actor.Id && g.DepartmentId == user.DepartmentId))
            : employees.Where(user => (actor.RolesMask & 1) != 0 && user.Id == actor.Id || (actor.RolesMask & 2) != 0 && user.ManagerId == actor.Id);

        if (input.DepartmentId is { } department)
        {
            if (!actor.HasRole(UserRole.Director))
                throw new JusticeException(403, "role_forbidden", "Сводка подразделения доступна руководителю.");
            if (!await db.DepartmentAccess.AnyAsync(grant =>
                grant.DirectorId == actor.Id && grant.DepartmentId == department, ct))
                throw new JusticeException(403, "SCOPE_FORBIDDEN", "Подразделение недоступно.");
            employees = employees.Where(user => user.DepartmentId == department);
        }

        if (input.EmployeeId is { } employee)
        {
            employees = employees.Where(user => user.Id == employee);
            if (!await employees.AnyAsync(ct))
                throw new JusticeException(404, "employee_not_found", "Сотрудник недоступен.");
        }
        return employees;
    }

    public async Task<StatisticsDto> FilteredStatisticsAsync(Guid actor, PeriodQuery input, Guid[]? ids, CancellationToken ct)
    {
        ValidatePeriod(input.From, input.To);
        var user = await access.RequireAsync(actor, ct, UserRole.Employee, UserRole.Manager, UserRole.Director);
        var employees = await ScopeAsync(user, input, ct);
        if (ids != null)
            employees = employees.Where(x => ids.Contains(x.Id));
        return await ReadStatisticsAsync(employees, input, ct);
    }
    private async Task<StatisticsDto> ReadStatisticsAsync(IQueryable<Account> employees, PeriodQuery input, CancellationToken ct)
    {
        var startUtc = companyTime.StartOfDay(input.From);
        var endUtc = companyTime.StartOfDay(input.To);
        var tasks = await (from task in db.Set<WorkTask>().AsNoTracking()
                           join employee in employees on task.EmployeeId equals employee.Id
                           where task.Status == WorkStatus.Accepted && task.AcceptedAt >= startUtc && task.AcceptedAt < endUtc
                           orderby task.AcceptedAt, task.Id
                           select new StatisticsRow(task.Id, employee.Id, employee.DisplayName, task.Title,
                               task.AcceptedAt!.Value, task.ActualHours!.Value, task.WeightedHours!.Value, task.AcceptedReportId)
                           {
                               Version = task.Version,
                               Coefficient = task.Coefficient,
                               ActualMilliseconds = task.ActualMilliseconds ?? 0,
                               WeightedMilliseconds = task.WeightedMilliseconds ?? 0
                           })
            .ToListAsync(ct);
        var actual = tasks.Sum(x => x.ActualMilliseconds);
        var weighted = tasks.Sum(x => x.WeightedMilliseconds);
        var revision = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            input.From,
            input.To,
            timezone = companyTime.Zone.Id,
            rows = tasks.OrderBy(x => x.TaskId).Select(x => new { x.TaskId, x.EmployeeId, x.Version, x.AcceptedAt, x.Coefficient, x.ActualMilliseconds, x.WeightedMilliseconds }).ToArray()
        })));
        return new StatisticsDto(input.From, input.To, tasks.Count, RoundHours(actual / 3600000m), RoundHours(weighted / 3600000m), tasks)
        {
            Timezone = companyTime.Zone.Id,
            Revision = revision,
            ActualMilliseconds = actual,
            WeightedMilliseconds = weighted
        };
    }

    private static PaymentDto ToPayment(Payment payment)
    {
        var revisions = payment.Revisions.OrderByDescending(revision => revision.Version)
            .Select(revision => new PaymentRevisionDto(revision.Version, revision.Salary, revision.Bonus,
                revision.Reason, revision.SavedAt, revision.AuthorName,
                JsonSerializer.Deserialize<StatisticsDto>(revision.StatisticsJson)!)).ToArray();
        return new PaymentDto(payment.Id, payment.EmployeeId, payment.Employee.DisplayName,
            payment.From, payment.To, revisions[0], revisions);
    }

    private static decimal RoundHours(decimal hours) => Math.Round(hours, 2, MidpointRounding.AwayFromZero);

    private static void ValidatePeriod(DateOnly from, DateOnly to)
    {
        if (from == default || to <= from)
            throw AccountsService.Validation("to", "Дата окончания должна следовать за датой начала.");
    }

    private static void ValidateAmount(decimal value, string field)
    {
        if (value < 0 || value > 9999999999999999.99m || ((decimal.GetBits(value)[3] >> 16) & 255) > 2)
            throw AccountsService.Validation(field, "Введите неотрицательную сумму с точностью до двух знаков.");
    }
}
