using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Common;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Tasks;

/// <summary>Исправляет интервалы по решению менеджера с причиной и аудитом.</summary>
public sealed class TaskIntervalService(JusticeDb db, TaskMutationExecutor executor)
{
    public Task<WorkTaskDto> CorrectAsync(
        Guid actor,
        Guid taskId,
        CorrectIntervalRequest input,
        CancellationToken cancellationToken = default)
    {
        return executor.ExecuteAsync(
            actor,
            taskId,
            UserRole.Manager,
            "correct_interval",
            input.RequestId,
            input,
            async (task, manager, now) =>
            {
                var reason = WorkflowRules.RequiredText(input.Reason, "reason", "Причина исправления", 2000);
                var start = TimestampPrecision.Milliseconds(input.Start);
                var end = TimestampPrecision.Milliseconds(input.End);
                if (end <= start || end > now)
                {
                    throw WorkflowRules.Invalid("end", "Конец интервала должен быть позже начала.");
                }

                WorkTaskState.For(task.Status).CheckCanCorrect();
                var interval = task.Intervals.SingleOrDefault(interval => interval.Id == input.IntervalId) ?? throw WorkflowRules.Missing();
                WorkflowRules.CheckVersion(interval.Version, input.Version);
                if (input.CloseOpen != (interval.End is null))
                {
                    throw WorkflowRules.Conflict("INTERVAL_STATE", "Выберите исправление закрытого или исключительное закрытие открытого интервала.");
                }

                if (input.CloseOpen && start != interval.Start)
                {
                    throw WorkflowRules.Invalid("startUtc", "При закрытии начало интервала неизменно.");
                }

                var overlaps = await db.Set<WorkInterval>()
                .AnyAsync(other => other.EmployeeId == task.EmployeeId && other.Id != interval.Id && other.Start < end && (other.End == null || other.End > start), cancellationToken);
                if (overlaps)
                {
                    throw WorkflowRules.Conflict("interval_overlap", "Исправленный интервал пересекается с другим.");
                }

                db.Audit.Add(new AuditEntry
                {
                    ActorId = manager.Id,
                    OccurredAt = now,
                    Area = "workflow",
                    Action = "interval_corrected",
                    Target = interval.Id.ToString("D"),
                    Details = JsonSerializer.Serialize(new
                    {
                        taskId = task.Id,
                        reason,
                        previous = new
                        {
                            interval.Start,
                            interval.End
                        },
                        current = new
                        {
                            Start = start,
                            End = end
                        }
                    })
                });
                if (interval.End is null)
                {
                    task.TimerState = TimerState.Finished;
                }

                interval.Start = start;
                interval.End = end;
                interval.Version++;
                return null;
            },
            cancellationToken);
    }
}
