using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Data;
using Justice.Web.Infrastructure.Time;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;
using static Justice.Web.Api.ApiRequest;

namespace Justice.Web.Api;

public sealed class TaskListQuery(JusticeDb db, IAccess access, CompanyTime company)
{
    public async Task<PageResult<V1Task>> ReadAsync(HttpContext httpContext, CancellationToken cancellationToken)
    {
        var actor = CurrentUserId(httpContext);
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager);
        var query = db.Set<WorkTask>().AsNoTracking()
        .Where(task => (user.RolesMask & 1) != 0 && task.EmployeeId == actor || (user.RolesMask & 2) != 0 && task.Employee.ManagerId == actor);
        if (httpContext.Request.Query["status"].FirstOrDefault() is { } status)
        {
            var requestedStatus = V1Mapping.Status(status);
            query = query.Where(task => task.Status == requestedStatus);
        }

        if (OptionalDate(httpContext, "fromDate") is { } from)
        {
            query = query.Where(task => task.CreatedAt >= company.StartOfDay(from));
        }

        if (OptionalDate(httpContext, "toDate") is { } to)
        {
            query = query.Where(task => task.CreatedAt < company.StartOfDay(to));
        }

        var (page, pageSize) = ReadPagination(httpContext.Request);
        var total = await query.CountAsync(cancellationToken);
        if ((long)(page - 1) * pageSize >= total)
        {
            return new PageResult<V1Task>([], page, pageSize, total);
        }

        var records = await query.OrderByDescending(task => task.CreatedAt).ThenBy(task => task.Id).Skip((page - 1) * pageSize).Take(pageSize)
        .ToArrayAsync(cancellationToken);
        var ids = records.Select(x => x.Id).ToArray();
        var activeIntervals = await db.Set<WorkInterval>().AsNoTracking().Where(interval => ids.Contains(interval.TaskId) && interval.End == null)
        .ToDictionaryAsync(interval => interval.TaskId, interval => interval.Id, cancellationToken);
        var rows = records
        .Select(task => new V1Task(
                task.Id,
                task.Version,
                task.Title,
                task.Description,
                task.ExpectedResult,
                task.EmployeeId,
                JsonSerializer.Deserialize<Dictionary<string, string>>(task.AttributesJson) ?? [],
                task.CreatedAt,
                V1Mapping.Status(task.Status),
                task.ScaleVersionId,
                task.Coefficient,
                task.AcceptedAt,
                activeIntervals.TryGetValue(task.Id, out var interval) ? interval : null)).ToArray();
        return new PageResult<V1Task>(rows, page, pageSize, total);
    }
}
