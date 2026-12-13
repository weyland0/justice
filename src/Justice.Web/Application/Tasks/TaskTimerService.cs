using Justice.Contracts;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Tasks;

/// <summary>Начинает и завершает интервалы работы; допустимость команды проверяется правилами состояния.</summary>
public sealed class TaskTimerService(JusticeDb db, TaskMutationExecutor executor)
{
    public async Task<WorkTaskDto> TimerAsync(
        Guid actor,
        Guid taskId,
        TimerCommandRequest input,
        CancellationToken cancellationToken = default)
    {
        return await executor.ExecuteAsync(
            actor,
            taskId,
            UserRole.Employee,
            "timer",
            input.RequestId,
            input,
            async (task, _, now) =>
            {
                WorkflowRules.CheckVersion(task.Version, input.Version);
                var nextStatus = WorkTaskState.For(task.Status).Track(task.TimerState, input.Action);
                WorkInterval? affected;
                if (input.Action is TimerAction.Start or TimerAction.Resume)
                {
                    if (await db.Set<WorkInterval>()
                        .AnyAsync(interval => interval.EmployeeId == task.EmployeeId && (interval.End == null || interval.End > now), cancellationToken))
                    {
                        throw WorkflowRules.Conflict("active_interval", "Завершите текущий интервал работы.");
                    }

                    affected = new WorkInterval
                    {
                        Id = Guid.NewGuid(),
                        TaskId = task.Id,
                        EmployeeId = task.EmployeeId,
                        Start = now
                    };
                    task.Intervals.Add(affected);
                    db.Set<WorkInterval>().Add(affected);
                    task.TimerState = TimerState.Running;
                    task.Status = nextStatus;
                }
                else
                {
                    var open = task.Intervals.SingleOrDefault(interval => interval.End == null);
                    if (open is not null)
                    {
                        if (input.IntervalId != open.Id)
                        {
                            throw WorkflowRules.Conflict("INTERVAL_CHANGED", "Открытый интервал изменился. Обновите задачу.");
                        }

                        if (now <= open.Start)
                        {
                            throw WorkflowRules.Conflict("interval_order", "Текущее время раньше начала интервала.");
                        }

                        open.End = now;
                        open.Version++;
                    }

                    affected = open ?? task.Intervals.MaxBy(interval => interval.Start);
                    task.TimerState = input.Action == TimerAction.Pause ? TimerState.Paused : TimerState.Finished;
                }

                var action = input.Action switch
                {
                    TimerAction.Start => "timer_started",
                    TimerAction.Pause => "timer_paused",
                    TimerAction.Resume => "timer_resumed",
                    TimerAction.Finish => "timer_finished",
                    _ => throw new ArgumentOutOfRangeException(nameof(input))
                };
                return new WorkflowAudit(action, IntervalId: affected?.Id);
            },
            cancellationToken);
    }
}
