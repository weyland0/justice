using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Api;

public sealed class AuditQueries(JusticeDb db, IAccess access, PaymentQueries paymentQueries)
{
    public async Task<IReadOnlyList<V1Audit>> TaskAuditAsync(Guid actor, Guid id, CancellationToken cancellationToken)
    {
        var u = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager, UserRole.Director);
        if (!await db.Set<WorkTask>()
            .AnyAsync(t => t.Id == id && ((u.RolesMask & 1) != 0 && t.EmployeeId == actor || (u.RolesMask & 2) != 0 && t.Employee.ManagerId == actor || (u.RolesMask & 8) != 0 && t.Status == WorkStatus.Accepted && db.DepartmentAccess.Any(g => g.DirectorId == actor && g.DepartmentId == t.Employee.DepartmentId)), cancellationToken))
        {
            throw new JusticeException(404, "NOT_FOUND", "Задача недоступна.");
        }

        var intervals = await db.Set<WorkInterval>().Where(x => x.TaskId == id).Select(x => x.Id).ToListAsync(cancellationToken);
        var targets = intervals.Append(id).Select(x => x.ToString("D")).ToArray();
        var rows = await db.Audit.AsNoTracking().Where(x => targets.Contains(x.Target)).OrderByDescending(x => x.OccurredAt).ToListAsync(cancellationToken);
        return rows.Select(x => Project(x, intervals.Contains(Guid.Parse(x.Target)) ? "INTERVAL" : "TASK")).ToArray();
    }

    public async Task<IReadOnlyList<V1Audit>> AuditAsync(
        Guid actor,
        string? objectType,
        Guid? objectId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken cancellationToken)
    {
        var u = await access.RequireAsync(
            actor,
            cancellationToken,
            UserRole.Administrator,
            UserRole.Manager,
            UserRole.Director,
            UserRole.Employee);
        var q = db.Audit.AsNoTracking().AsQueryable();
        if (from != null)
        {
            q = q.Where(x => x.OccurredAt >= from);
        }

        if (to != null)
        {
            q = q.Where(x => x.OccurredAt < to);
        }

        var tasks = await db.Set<WorkTask>()
        .Where(t => (u.RolesMask & 2) != 0 && t.Employee.ManagerId == actor || (u.RolesMask & 1) != 0 && t.EmployeeId == actor)
        .Select(t => t.Id)
        .ToListAsync(cancellationToken);
        var intervals = await db.Set<WorkInterval>().Where(i => tasks.Contains(i.TaskId)).Select(i => i.Id).ToListAsync(cancellationToken);
        var payments = await paymentQueries.Scope(u).Select(p => p.Id).ToListAsync(cancellationToken);
        var scales = u.HasRole(UserRole.Director) ? await db.Set<ScaleVersion>().Select(x => x.Id).ToListAsync(cancellationToken) : [];
        var targets = tasks.Concat(intervals).Concat(payments).Concat(scales).ToHashSet();
        var targetStrings = targets.Select(x => x.ToString("D")).ToArray();
        var isAdmin = u.HasRole(UserRole.Administrator);
        var entries = await q.Where(x => isAdmin && x.Area == "access" || targetStrings.Contains(x.Target)).OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id)
        .ToListAsync(cancellationToken);
        var result = new List<V1Audit>();
        foreach (var x in entries)
        {
            if (!Guid.TryParse(x.Target, out var id))
            {
                continue;
            }

            if (!(x.Area == "access" && u.HasRole(UserRole.Administrator)) && !targets.Contains(id))
            {
                continue;
            }

            var type = x.Area == "access" ? "USER" : tasks.Contains(id) ? "TASK" : intervals.Contains(id) ? "INTERVAL" : payments.Contains(id) ? "PAYMENT" : "SCALE";
            if (objectType != null && objectType != type || objectId != null && objectId != id)
            {
                continue;
            }

            string? reason = null;
            object? before = null, after = null;
            try
            {
                using var json = JsonDocument.Parse(x.Details);
                var e = json.RootElement;
                if (e.TryGetProperty("reason", out var why) && why.ValueKind == JsonValueKind.String)
                {
                    reason = why.GetString();
                }

                if (e.TryGetProperty("before", out var b))
                {
                    before = b.Clone();
                }
                else if (e.TryGetProperty("previous", out b))
                {
                    before = b.Clone();
                }

                if (e.TryGetProperty("after", out var a))
                {
                    after = a.Clone();
                }
                else if (e.TryGetProperty("current", out a))
                {
                    after = a.Clone();
                }
                else
                {
                    after = e.Clone();
                }
            }
            catch (JsonException)
            {
                after = x.Details;
            }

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
            {
                reason = why.GetString();
            }

            if (e.TryGetProperty("before", out var b))
            {
                before = b.Clone();
            }
            else if (e.TryGetProperty("previous", out b))
            {
                before = b.Clone();
            }

            if (e.TryGetProperty("after", out var a))
            {
                after = a.Clone();
            }
            else if (e.TryGetProperty("current", out a))
            {
                after = a.Clone();
            }
            else
            {
                after = e.Clone();
            }
        }
        catch (JsonException)
        {
            after = x.Details;
        }

        return new(x.Id, type, Guid.Parse(x.Target), x.Action, x.ActorId, x.OccurredAt, reason, before, after);
    }
}
