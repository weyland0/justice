using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Application.Common;
using Justice.Web.Application.Statistics;
using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Payments;

/// <summary>Сохраняет решения менеджера об оплате и неизменяемые редакции их истории.</summary>
public sealed class PaymentService(
    JusticeDb db,
    IAccess access,
    TimeProvider clock,
    StatisticsService statistics,
    StatisticsScope scope,
    ManagementAudit audit) : IPayments
{
    public async Task<IReadOnlyList<PaymentDto>> ListPaymentsAsync(Guid actor, PeriodQuery input, CancellationToken cancellationToken = default)
    {
        PeriodRules.Validate(input.From, input.To);
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager, UserRole.Director);
        IQueryable<Account> employees;
        if (user.HasRole(UserRole.Director) && input.DepartmentId == null)
        {
            employees = db.Accounts.AsNoTracking().Where(account =>
                db.DepartmentAccess.Any(grant =>
                    grant.DirectorId == actor && grant.DepartmentId == account.DepartmentId));
        }
        else
        {
            employees = await scope.ResolveAsync(user, input, cancellationToken);
        }

        return (await db.Set<Payment>().AsNoTracking()
            .Where(payment => employees.Any(employee => employee.Id == payment.EmployeeId) && payment.From >= input.From && payment.To <= input.To)
            .Include(payment => payment.Employee)
            .Include(payment => payment.Revisions)
            .OrderByDescending(payment => payment.From)
            .ThenBy(payment => payment.Employee.DisplayName)
            .ToListAsync(cancellationToken)).ConvertAll(PaymentMapping.ToDto);
    }

    public async Task<PaymentDto> SavePaymentAsync(Guid actor, SavePaymentRequest input, CancellationToken cancellationToken = default)
    {
        PeriodRules.Validate(input.From, input.To);
        if (input.RequestId == Guid.Empty)
        {
            throw InputValidation.Error("requestId", "Укажите идентификатор запроса.");
        }

        PaymentRules.ValidateAmount(input.Salary, "salary");
        if (input.Bonus is { } bonus)
        {
            PaymentRules.ValidateAmount(bonus, "bonus");
        }

        var reason = InputValidation.RequiredText(input.Reason, 2000, "reason", "обоснование");
        await using var transaction = await db.BeginUnitAsync(cancellationToken);
        var manager = await access.RequireAsync(actor, cancellationToken, UserRole.Manager);
        const string operation = "payment.save";
        var requestLock = $"payment:{actor:D}:{input.RequestId:D}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({requestLock}, 0))", cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT \"Id\" FROM \"Accounts\" WHERE \"Id\" = {input.EmployeeId} FOR UPDATE", cancellationToken);
        var period = new PeriodQuery(input.From, input.To, input.EmployeeId);
        if (!await db.Accounts.AnyAsync(x => x.Id == input.EmployeeId && x.ManagerId == actor, cancellationToken))
        {
            throw new JusticeException(404, "NOT_FOUND", "Сотрудник недоступен менеджеру.");
        }

        var employees = db.Accounts.AsNoTracking().Where(x => x.Id == input.EmployeeId && x.ManagerId == actor);
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));
        var receipt = await db.RequestReceipts.FindAsync([
                actor,
                operation,
                input.RequestId
            ], cancellationToken);
        if (receipt is not null)
        {
            if (receipt.Fingerprint != fingerprint)
            {
                throw new JusticeException(409, "IDEMPOTENCY_CONFLICT", "Этот идентификатор уже использован для другого запроса.");
            }

            return JsonSerializer.Deserialize<PaymentDto>(receipt.Response)!;
        }

        var payment = await db.Set<Payment>().Include(item => item.Employee).Include(item => item.Revisions)
        .SingleOrDefaultAsync(item => item.EmployeeId == input.EmployeeId && item.From == input.From && item.To == input.To, cancellationToken);
        if (payment?.Version != input.Version)
        {
            throw new JusticeException(409, "VERSION_CONFLICT", "Решение изменилось. Обновите данные и повторите действие.");
        }

        if (payment is null)
        {
            if (await db.Set<Payment>().AnyAsync(p => p.EmployeeId == input.EmployeeId && p.From < input.To && input.From < p.To, cancellationToken))
            {
                throw new JusticeException(409, "PERIOD_OVERLAP", "Период пересекается с существующим решением.");
            }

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

        var snapshot = await statistics.ReadForEmployeesAsync(employees, period, cancellationToken);
        if (snapshot.Revision != input.StatisticsRevision)
        {
            throw new JusticeException(409, "STATS_CHANGED", "Статистика изменилась. Обновите её и подтвердите суммы повторно.");
        }

        var prior = payment.Version > 0 ? PaymentMapping.ToDto(payment).Current : null;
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
        audit.Record(
            actor,
            "Сохранено решение об оплате",
            payment.Id.ToString(),
            JsonSerializer.Serialize(new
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
        var result = PaymentMapping.ToDto(payment);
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
}
