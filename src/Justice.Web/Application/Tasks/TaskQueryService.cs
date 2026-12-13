using System.Data;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Application.Common;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Tasks;

public sealed class TaskQueryService(JusticeDb db, IAccess access, TaskStorage storage, TimeProvider clock)
{
    public async Task<IReadOnlyList<WorkTaskDto>> ListAsync(Guid actor, WorkStatus? status = null, CancellationToken cancellationToken = default)
    {
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager);
        if (status.HasValue && !Enum.IsDefined(status.Value))
        {
            throw WorkflowRules.Invalid("status", "Неизвестный статус задачи.");
        }

        await using var transaction = await db.BeginUnitAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var query = storage.Scoped(storage.Details().AsNoTracking(), user);
        if (status.HasValue)
        {
            query = query.Where(task => task.Status == status.Value);
        }

        var tasks = await query.OrderByDescending(task => task.CreatedAt).ThenBy(task => task.Id).ToListAsync(cancellationToken);
        var now = TimestampPrecision.Milliseconds(clock.GetUtcNow());
        await transaction.CommitAsync(cancellationToken);
        return tasks.Select(task => TaskMapping.ToDto(task, now)).ToArray();
    }

    public async Task<WorkTaskDto> GetAsync(Guid actor, Guid taskId, CancellationToken cancellationToken = default)
    {
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager, UserRole.Director);
        await using var transaction = await db.BeginUnitAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var task = await storage.Scoped(storage.Details().AsNoTracking(), user).SingleOrDefaultAsync(task => task.Id == taskId, cancellationToken) ?? throw WorkflowRules.Missing();
        await transaction.CommitAsync(cancellationToken);
        return TaskMapping.ToDto(task, TimestampPrecision.Milliseconds(clock.GetUtcNow()));
    }
}
