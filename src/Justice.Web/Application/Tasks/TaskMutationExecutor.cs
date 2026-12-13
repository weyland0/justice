using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Application.Common;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Tasks;

/// <summary>Выполняет изменение задачи в транзакции: права, блокировка, повтор запроса, аудит и сохранение.</summary>
public sealed class TaskMutationExecutor(JusticeDb db, IAccess access, TaskStorage storage, TimeProvider clock)
{
    internal async Task<WorkTaskDto> ExecuteAsync<TInput>(
        Guid actor,
        Guid taskId,
        UserRole requiredRole,
        string operation,
        Guid? requestId,
        TInput input,
        Func<WorkTask, Account, DateTimeOffset, Task<WorkflowAudit?>> change,
        CancellationToken cancellationToken)
    {
        var user = await access.RequireAsync(actor, cancellationToken, requiredRole);
        if (requestId == Guid.Empty)
        {
            throw WorkflowRules.Invalid("requestId", "Укажите идентификатор команды.");
        }

        await using var transaction = await db.BeginUnitAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var mutationScope = requiredRole == UserRole.Employee ? db.Set<WorkTask>().Where(t => t.EmployeeId == actor) : db.Set<WorkTask>().Where(t => t.Employee.ManagerId == actor);
        var employeeId = await mutationScope.AsNoTracking().Where(task => task.Id == taskId).Select(task => (Guid?)task.EmployeeId)
        .SingleOrDefaultAsync(cancellationToken) ?? throw WorkflowRules.Missing();
        // Separate receipt locking covers simultaneous retries for different tasks by the same manager.
        if (requestId.HasValue)
        {
            var key = $"workflow:{actor:D}:{operation}:{requestId.Value:D}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        }

        await storage.LockEmployeeAsync(employeeId, cancellationToken);
        // Apply the scope again after the lock so concurrent reassignments are observed.
        var task = await storage.Details().Where(t => requiredRole == UserRole.Employee ? t.EmployeeId == actor : t.Employee.ManagerId == actor)
        .SingleOrDefaultAsync(task => task.Id == taskId, cancellationToken) ?? throw WorkflowRules.Missing();
        RequestReceipt? receipt = null;
        if (requestId.HasValue)
        {
            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                taskId,
                input
            })));
            receipt = await db.RequestReceipts.FindAsync([
                    actor,
                    operation,
                    requestId.Value
                ], cancellationToken);
            if (receipt is not null)
            {
                if (receipt.Fingerprint != fingerprint)
                {
                    throw WorkflowRules.Conflict("IDEMPOTENCY_CONFLICT", "Этот идентификатор уже использован для другой команды.");
                }

                var replay = JsonSerializer.Deserialize<WorkTaskDto>(receipt.Response) ?? throw new InvalidOperationException("The saved workflow response is missing.");
                await transaction.CommitAsync(cancellationToken);
                return replay;
            }

            receipt = new RequestReceipt
            {
                ActorId = actor,
                Operation = operation,
                RequestId = requestId.Value,
                Fingerprint = fingerprint
            };
        }

        var now = TimestampPrecision.Milliseconds(clock.GetUtcNow());
        var previousStatus = task.Status;
        var previousTimer = task.TimerState;
        var previousIntervals = task.Intervals.Select(i => new IntervalDto(i.Id, i.Start, i.End, i.Version)).ToArray();
        if (await change(task, user, now) is { } audit)
        {
            db.Audit.Add(new AuditEntry
            {
                ActorId = user.Id,
                OccurredAt = now,
                Area = "workflow",
                Action = audit.Action,
                Target = taskId.ToString("D"),
                Details = JsonSerializer.Serialize(new
                {
                    taskId,
                    requestId,
                    intervalId = audit.IntervalId,
                    reportId = audit.ReportId,
                    revision = audit.Revision,
                    reason = audit.Reason,
                    before = new
                    {
                        status = previousStatus,
                        timer = previousTimer,
                        version = task.Version,
                        intervals = previousIntervals
                    },
                    after = new
                    {
                        status = task.Status,
                        timer = task.TimerState,
                        version = task.Version + 1,
                        intervals = task.Intervals.Select(i => new IntervalDto(i.Id, i.Start, i.End, i.Version)).ToArray()
                    },
                    transition = new
                    {
                        fromStatus = previousStatus.ToString(),
                        toStatus = task.Status.ToString(),
                        fromTimer = previousTimer.ToString(),
                        toTimer = task.TimerState.ToString()
                    }
                })
            });
        }

        task.Version++;
        var result = TaskMapping.ToDto(task, now);
        if (receipt is not null)
        {
            receipt.Response = JsonSerializer.Serialize(result);
            db.RequestReceipts.Add(receipt);
        }

        await storage.SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
