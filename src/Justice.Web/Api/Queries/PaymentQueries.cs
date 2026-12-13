using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Api;

public sealed class PaymentQueries(JusticeDb db, IAccess access)
{
    internal IQueryable<Payment> Scope(Account u)
    {
        return db.Set<Payment>().AsNoTracking()
        .Where(p => (u.RolesMask & 1) != 0 && p.EmployeeId == u.Id || (u.RolesMask & 2) != 0 && p.Employee.ManagerId == u.Id || (u.RolesMask & 8) != 0 && db.DepartmentAccess.Any(g => g.DirectorId == u.Id && g.DepartmentId == p.Employee.DepartmentId));
    }

    public async Task<IReadOnlyList<V1Payment>> PaymentsAsync(
        Guid actor,
        Guid? employee,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken)
    {
        var u = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager, UserRole.Director);
        if (from.HasValue != to.HasValue || from.HasValue && to <= from)
        {
            throw V1Mapping.Invalid("endDate");
        }

        var query = Scope(u);
        if (employee != null)
        {
            query = query.Where(x => x.EmployeeId == employee);
        }

        if (from != null)
        {
            query = query.Where(x => x.From >= from && x.To <= to);
        }

        var payments = await query.Include(x => x.Revisions).OrderByDescending(x => x.From).ThenBy(x => x.Id).ToListAsync(cancellationToken);
        return payments.Select(x => Payment(x, null)).ToArray();
    }

    public async Task<V1Payment> PaymentAsync(Guid actor, Guid id, long? revision, CancellationToken cancellationToken)
    {
        var u = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager, UserRole.Director);
        var p = await Scope(u).Include(x => x.Revisions).SingleOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw new JusticeException(404, "NOT_FOUND", "Решение недоступно.");
        return Payment(p, revision);
    }

    private static V1Payment Payment(Payment p, long? number)
    {
        var r = p.Revisions.SingleOrDefault(x => x.Version == (number ?? p.Version)) ?? throw new JusticeException(404, "NOT_FOUND", "Редакция не найдена.");
        return new(
            p.Id,
            p.EmployeeId,
            p.From,
            p.To,
            r.Version,
            "RUB",
            r.Salary,
            r.Bonus,
            r.Reason,
            r.AuthorId,
            r.SavedAt,
            V1Mapping.Statistics(EnrichLegacy(JsonSerializer.Deserialize<StatisticsDto>(r.StatisticsJson)!)),
            p.Revisions.OrderBy(x => x.Version).Select(x => new V1PaymentRevision(x.Version, x.AuthorId, x.SavedAt)).ToArray());
    }

    private static StatisticsDto EnrichLegacy(StatisticsDto x)
    {
        if (x.Revision.Length > 0)
        {
            return x;
        }

        var rows = x.Tasks
        .Select(t => t with
        {
            ActualMilliseconds = (long)decimal.Round(t.ActualHours * 3600000m, 0, MidpointRounding.AwayFromZero),
            WeightedMilliseconds = t.WeightedHours * 3600000m,
            Coefficient = t.ActualHours == 0 ? 1 : t.WeightedHours / t.ActualHours
        }).ToArray();
        return x with
        {
            ActualMilliseconds = rows.Sum(t => t.ActualMilliseconds),
            WeightedMilliseconds = rows.Sum(t => t.WeightedMilliseconds),
            Tasks = rows,
            Revision = "LEGACY_SNAPSHOT"
        };
    }
}
