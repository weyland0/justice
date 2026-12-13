using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Data;
using Justice.Web.Services;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;
namespace Justice.Web.Api;

public sealed class V1Queries(JusticeDb db, IAccess access, ManagementService management)
{
    public async Task<StatisticsDto> StatisticsAsync(Guid actor, DateOnly from, DateOnly to, Guid? department, Guid[]? ids, CancellationToken ct)
    {
        var u = await access.RequireAsync(actor, ct, UserRole.Employee, UserRole.Manager, UserRole.Director);
        var eligible = Employees(u, department);
        if (department != null && !await db.DepartmentAccess.AnyAsync(x => x.DirectorId == actor && x.DepartmentId == department, ct))
            throw new JusticeException(403, "SCOPE_FORBIDDEN", "Подразделение недоступно.");
        if (department == null && !u.HasRole(UserRole.Employee) && !u.HasRole(UserRole.Manager))
            throw V1Mapping.Invalid("departmentId");
        if (ids != null)
        {
            if (ids.Length == 0 || await eligible.CountAsync(x => ids.Contains(x.Id), ct) != ids.Length)
                throw new JusticeException(403, "SCOPE_FORBIDDEN", "Выбран недоступный сотрудник.");
        }
        return await management.FilteredStatisticsAsync(actor, new(from, to, null, department), ids, ct);
    }
    private IQueryable<Account> Employees(Account u, Guid? department = null)
    {
        var q = db.Accounts.AsNoTracking();
        if (department != null)
            return q.Where(x => x.DepartmentId == department && (u.RolesMask & 8) != 0 && db.DepartmentAccess.Any(g => g.DirectorId == u.Id && g.DepartmentId == department));
        return q.Where(x => (u.RolesMask & 1) != 0 && x.Id == u.Id || (u.RolesMask & 2) != 0 && x.ManagerId == u.Id);
    }
    private IQueryable<Payment> PaymentScope(Account u) => db.Set<Payment>().AsNoTracking().Where(p =>
        (u.RolesMask & 1) != 0 && p.EmployeeId == u.Id || (u.RolesMask & 2) != 0 && p.Employee.ManagerId == u.Id ||
        (u.RolesMask & 8) != 0 && db.DepartmentAccess.Any(g => g.DirectorId == u.Id && g.DepartmentId == p.Employee.DepartmentId));
    public async Task<IReadOnlyList<V1Payment>> PaymentsAsync(Guid actor, Guid? employee, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var u = await access.RequireAsync(actor, ct, UserRole.Employee, UserRole.Manager, UserRole.Director);
        if (from.HasValue != to.HasValue || from.HasValue && to <= from)
            throw V1Mapping.Invalid("endDate");
        var query = PaymentScope(u);
        if (employee != null)
            query = query.Where(x => x.EmployeeId == employee);
        if (from != null)
            query = query.Where(x => x.From >= from && x.To <= to);
        var payments = await query.Include(x => x.Revisions).OrderByDescending(x => x.From).ThenBy(x => x.Id).ToListAsync(ct);
        return payments.Select(x => Payment(x, null)).ToArray();
    }
    public async Task<V1Payment> PaymentAsync(Guid actor, Guid id, long? revision, CancellationToken ct)
    {
        var u = await access.RequireAsync(actor, ct, UserRole.Employee, UserRole.Manager, UserRole.Director);
        var p = await PaymentScope(u).Include(x => x.Revisions).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new JusticeException(404, "NOT_FOUND", "Решение недоступно.");
        return Payment(p, revision);
    }
    private static V1Payment Payment(Payment p, long? number)
    {
        var r = p.Revisions.SingleOrDefault(x => x.Version == (number ?? p.Version)) ?? throw new JusticeException(404, "NOT_FOUND", "Редакция не найдена.");
        return new(p.Id, p.EmployeeId, p.From, p.To, r.Version, "RUB", r.Salary, r.Bonus, r.Reason, r.AuthorId, r.SavedAt, V1Mapping.Statistics(EnrichLegacy(JsonSerializer.Deserialize<StatisticsDto>(r.StatisticsJson)!)), p.Revisions.OrderBy(x => x.Version).Select(x => new V1PaymentRevision(x.Version, x.AuthorId, x.SavedAt)).ToArray());
    }
    private static StatisticsDto EnrichLegacy(StatisticsDto x)
    {
        if (x.Revision.Length > 0)
            return x;
        var rows = x.Tasks.Select(t => t with { ActualMilliseconds = (long)decimal.Round(t.ActualHours * 3600000m, 0, MidpointRounding.AwayFromZero), WeightedMilliseconds = t.WeightedHours * 3600000m, Coefficient = t.ActualHours == 0 ? 1 : t.WeightedHours / t.ActualHours }).ToArray();
        return x with
        {
            ActualMilliseconds = rows.Sum(t => t.ActualMilliseconds),
            WeightedMilliseconds = rows.Sum(t => t.WeightedMilliseconds),
            Tasks = rows,
            Revision = "LEGACY_SNAPSHOT"
        };
    }
    public async Task<IReadOnlyList<V1Audit>> TaskAuditAsync(Guid actor, Guid id, CancellationToken ct)
    {
        var u = await access.RequireAsync(actor, ct, UserRole.Employee, UserRole.Manager, UserRole.Director);
        if (!await db.Set<WorkTask>().AnyAsync(t => t.Id == id && ((u.RolesMask & 1) != 0 && t.EmployeeId == actor || (u.RolesMask & 2) != 0 && t.Employee.ManagerId == actor || (u.RolesMask & 8) != 0 && t.Status == WorkStatus.Accepted && db.DepartmentAccess.Any(g => g.DirectorId == actor && g.DepartmentId == t.Employee.DepartmentId)), ct))
            throw new JusticeException(404, "NOT_FOUND", "Задача недоступна.");
        var intervals = await db.Set<WorkInterval>().Where(x => x.TaskId == id).Select(x => x.Id).ToListAsync(ct);
        var targets = intervals.Append(id).Select(x => x.ToString("D")).ToArray();
        var rows = await db.Audit.AsNoTracking().Where(x => targets.Contains(x.Target)).OrderByDescending(x => x.OccurredAt).ToListAsync(ct);
        return rows.Select(x => Project(x, intervals.Contains(Guid.Parse(x.Target)) ? "INTERVAL" : "TASK")).ToArray();
    }
    public async Task<IReadOnlyList<V1Audit>> AuditAsync(Guid actor, string? objectType, Guid? objectId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        var u = await access.RequireAsync(actor, ct, UserRole.Administrator, UserRole.Manager, UserRole.Director, UserRole.Employee);
        var q = db.Audit.AsNoTracking().AsQueryable();
        if (from != null)
            q = q.Where(x => x.OccurredAt >= from);
        if (to != null)
            q = q.Where(x => x.OccurredAt < to);
        var tasks = await db.Set<WorkTask>().Where(t => (u.RolesMask & 2) != 0 && t.Employee.ManagerId == actor || (u.RolesMask & 1) != 0 && t.EmployeeId == actor).Select(t => t.Id).ToListAsync(ct);
        var intervals = await db.Set<WorkInterval>().Where(i => tasks.Contains(i.TaskId)).Select(i => i.Id).ToListAsync(ct);
        var payments = await PaymentScope(u).Select(p => p.Id).ToListAsync(ct);
        var scales = u.HasRole(UserRole.Director) ? await db.Set<ScaleVersion>().Select(x => x.Id).ToListAsync(ct) : [];
        var targets = tasks.Concat(intervals).Concat(payments).Concat(scales).ToHashSet();
        var targetStrings = targets.Select(x => x.ToString("D")).ToArray();
        var isAdmin = u.HasRole(UserRole.Administrator);
        var entries = await q.Where(x => isAdmin && x.Area == "access" || targetStrings.Contains(x.Target)).OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id).ToListAsync(ct);
        var result = new List<V1Audit>();
        foreach (var x in entries)
        {
            if (!Guid.TryParse(x.Target, out var id))
                continue;
            if (!(x.Area == "access" && u.HasRole(UserRole.Administrator)) && !targets.Contains(id))
                continue;
            var type = x.Area == "access" ? "USER" : tasks.Contains(id) ? "TASK" : intervals.Contains(id) ? "INTERVAL" : payments.Contains(id) ? "PAYMENT" : "SCALE";
            if (objectType != null && objectType != type || objectId != null && objectId != id)
                continue;
            string? reason = null;
            object? before = null, after = null;
            try
            {
                using var json = JsonDocument.Parse(x.Details);
                var e = json.RootElement;
                if (e.TryGetProperty("reason", out var why) && why.ValueKind == JsonValueKind.String)
                    reason = why.GetString();
                if (e.TryGetProperty("before", out var b))
                    before = b.Clone();
                else if (e.TryGetProperty("previous", out b))
                    before = b.Clone();
                if (e.TryGetProperty("after", out var a))
                    after = a.Clone();
                else if (e.TryGetProperty("current", out a))
                    after = a.Clone();
                else
                    after = e.Clone();
            }
            catch (JsonException) { after = x.Details; }
            result.Add(new(x.Id, type, id, x.Action, x.ActorId, x.OccurredAt, reason, before, after));
        }
        return result;
    }

    private static V1Audit Project(AuditEntry x, string type)
    {
        string? reason = null;
        object? before = null, after = null;
        try
        {
            using var json = JsonDocument.Parse(x.Details);
            var e = json.RootElement;
            if (e.TryGetProperty("reason", out var why) && why.ValueKind == JsonValueKind.String)
                reason = why.GetString();
            if (e.TryGetProperty("before", out var b))
                before = b.Clone();
            else if (e.TryGetProperty("previous", out b))
                before = b.Clone();
            if (e.TryGetProperty("after", out var a))
                after = a.Clone();
            else if (e.TryGetProperty("current", out a))
                after = a.Clone();
            else
                after = e.Clone();
        }
        catch (JsonException) { after = x.Details; }
        return new(x.Id, type, Guid.Parse(x.Target), x.Action, x.ActorId, x.OccurredAt, reason, before, after);
    }
}
