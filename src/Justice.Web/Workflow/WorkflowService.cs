using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Data;
using Justice.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Workflow;

public sealed class WorkflowService(
    JusticeDb db, IAccess access, IScaleSelection scales, TimeProvider clock) : IWorkflow
{
    public async Task<IReadOnlyList<WorkTaskDto>> ListAsync(Guid actor, WorkStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager);
        if (status.HasValue && !Enum.IsDefined(status.Value))
            throw WorkflowRules.Invalid("status", "Неизвестный статус задачи.");

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,
            cancellationToken);
        var query = Scoped(Details().AsNoTracking(), user);
        if (status.HasValue)
            query = query.Where(task => task.Status == status.Value);
        var tasks = await query.OrderByDescending(task => task.CreatedAt).ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
        var now = Now();
        await transaction.CommitAsync(cancellationToken);
        return tasks.Select(task => Snapshot(task, now)).ToArray();
    }

    public async Task<WorkTaskDto> GetAsync(Guid actor, Guid taskId,
        CancellationToken cancellationToken = default)
    {
        var user = await access.RequireAsync(actor, cancellationToken,
            UserRole.Employee, UserRole.Manager, UserRole.Director);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,
            cancellationToken);
        var task = await Scoped(Details().AsNoTracking(), user)
            .SingleOrDefaultAsync(task => task.Id == taskId, cancellationToken)
            ?? throw WorkflowRules.Missing();
        await transaction.CommitAsync(cancellationToken);
        return Snapshot(task, Now());
    }

    public async Task<WorkTaskDto> AssignAsync(Guid actor, AssignTaskRequest input,
        CancellationToken cancellationToken = default)
    {
        var manager = await access.RequireAsync(actor, cancellationToken, UserRole.Manager);
        var title = WorkflowRules.RequiredText(input.Title, "title", "Название", 200);
        var description = WorkflowRules.RequiredText(input.Description, "description", "Описание", 4000);
        var expectedResult = WorkflowRules.RequiredText(input.ExpectedResult, "expectedResult",
            "Ожидаемый результат", 4000);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted,
            cancellationToken);
        var eligible = db.Accounts.AsNoTracking().Where(employee => employee.Id == input.EmployeeId
            && employee.ManagerId == manager.Id && employee.Role == UserRole.Employee
            && employee.Status == AccountStatus.Active);
        if (!await eligible.AnyAsync(cancellationToken))
            throw WorkflowRules.Missing();
        await LockEmployeeAsync(input.EmployeeId, cancellationToken);
        var employee = await eligible.SingleOrDefaultAsync(cancellationToken) ?? throw WorkflowRules.Missing();

        var now = Now();
        var scale = await scales.SelectAsync(input.ScaleOptionId, now, cancellationToken);
        var task = new WorkTask
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            ManagerId = manager.Id,
            Title = title,
            Description = description,
            ExpectedResult = expectedResult,
            ScaleVersionId = scale.ScaleId,
            ScaleOptionId = input.ScaleOptionId,
            Coefficient = scale.Coefficient,
            Status = WorkStatus.Assigned,
            TimerState = TimerState.Idle,
            CreatedAt = now
        };
        db.Set<WorkTask>().Add(task);
        db.Audit.Add(new AuditEntry
        {
            ActorId = manager.Id, OccurredAt = now, Area = "workflow", Action = "assigned",
            Target = task.Id.ToString("D"),
            Details = JsonSerializer.Serialize(new { task.EmployeeId, task.ScaleVersionId, task.ScaleOptionId, task.Coefficient })
        });
        await SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Snapshot(task, now, employee.DisplayName);
    }

    public async Task<WorkTaskDto> TimerAsync(Guid actor, Guid taskId, TimerCommandRequest input,
        CancellationToken cancellationToken = default) =>
        await ChangeAsync(actor, taskId, UserRole.Employee, "timer", input.RequestId, input,
            async (task, _, now) =>
            {
                var nextStatus = WorkTaskState.For(task.Status).Track(task.TimerState, input.Action);
                WorkInterval? affected;
                if (input.Action is TimerAction.Start or TimerAction.Resume)
                {
                    if (await db.Set<WorkInterval>().AnyAsync(interval => interval.EmployeeId == task.EmployeeId
                        && (interval.End == null || interval.End > now), cancellationToken))
                    {
                        throw WorkflowRules.Conflict("active_interval", "Завершите текущий интервал работы.");
                    }

                    affected = new WorkInterval
                    {
                        Id = Guid.NewGuid(), TaskId = task.Id, EmployeeId = task.EmployeeId, Start = now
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
                        if (now < open.Start)
                            throw WorkflowRules.Conflict("interval_order", "Текущее время раньше начала интервала.");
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
            }, cancellationToken);

    public Task<WorkTaskDto> SubmitAsync(Guid actor, Guid taskId, SubmitReportRequest input,
        CancellationToken cancellationToken = default) =>
        ChangeAsync(actor, taskId, UserRole.Employee, "submit_report", input.RequestId, input,
            (task, user, now) =>
            {
                var text = WorkflowRules.RequiredText(input.Text, "text", "Результат", 8000);
                var link = WorkflowRules.OptionalLink(input.Link);
                WorkflowRules.CheckVersion(task.Version, input.Version);
                var nextStatus = WorkTaskState.For(task.Status).Submit(task);

                var report = new WorkReport
                {
                    Id = Guid.NewGuid(), TaskId = task.Id,
                    Revision = (task.Reports.MaxBy(report => report.Revision)?.Revision ?? 0) + 1,
                    SubmittedBy = user.Id, Text = text, Link = link, SubmittedAt = now
                };
                task.Reports.Add(report);
                db.Set<WorkReport>().Add(report);
                task.Status = nextStatus;
                task.TimerState = TimerState.Finished;
                return Task.FromResult<WorkflowAudit?>(new("report_submitted", ReportId: report.Id, Revision: report.Revision));
            }, cancellationToken);

    public Task<WorkTaskDto> ReviewAsync(Guid actor, Guid taskId, ReviewReportRequest input,
        CancellationToken cancellationToken = default) =>
        ChangeAsync(actor, taskId, UserRole.Manager, "review_report", input.RequestId, input,
            (task, manager, now) =>
            {
                if (!Enum.IsDefined(input.Decision))
                    throw WorkflowRules.Invalid("decision", "Неизвестное решение по отчёту.");
                var comment = input.Comment?.Trim();
                if (input.Decision == ReviewDecision.Return || !string.IsNullOrEmpty(comment))
                    comment = WorkflowRules.RequiredText(comment, "comment", "Комментарий", 2000);
                WorkflowRules.CheckVersion(task.Version, input.Version);

                var report = WorkTaskState.For(task.Status).Review(task, manager, input, comment, now);
                var action = input.Decision == ReviewDecision.Accept ? "report_accepted" : "report_returned";
                return Task.FromResult<WorkflowAudit?>(new(action, ReportId: report.Id, Revision: report.Revision,
                    Reason: report.Comment));
            }, cancellationToken);

    public Task<WorkTaskDto> CorrectAsync(Guid actor, Guid taskId, CorrectIntervalRequest input,
        CancellationToken cancellationToken = default) =>
        ChangeAsync(actor, taskId, UserRole.Manager, "correct_interval", null, input,
            async (task, manager, now) =>
            {
                var reason = WorkflowRules.RequiredText(input.Reason, "reason", "Причина исправления", 2000);
                var start = ToDatabasePrecision(input.Start);
                var end = ToDatabasePrecision(input.End);
                if (end <= start)
                    throw WorkflowRules.Invalid("end", "Конец интервала должен быть позже начала.");
                WorkTaskState.For(task.Status).CheckCanCorrect();

                var interval = task.Intervals.SingleOrDefault(interval => interval.Id == input.IntervalId)
                    ?? throw WorkflowRules.Missing();
                WorkflowRules.CheckVersion(interval.Version, input.Version);
                var overlaps = await db.Set<WorkInterval>().AnyAsync(other =>
                    other.EmployeeId == task.EmployeeId && other.Id != interval.Id && other.Start < end
                    && (other.End == null || other.End > start), cancellationToken);
                if (overlaps)
                    throw WorkflowRules.Conflict("interval_overlap", "Исправленный интервал пересекается с другим.");

                db.Audit.Add(new AuditEntry
                {
                    ActorId = manager.Id, OccurredAt = now, Area = "workflow", Action = "interval_corrected",
                    Target = interval.Id.ToString("D"),
                    Details = JsonSerializer.Serialize(new
                    {
                        taskId = task.Id, reason, previous = new { interval.Start, interval.End },
                        current = new { Start = start, End = end }
                    })
                });
                if (interval.End is null)
                    task.TimerState = TimerState.Finished;
                interval.Start = start;
                interval.End = end;
                interval.Version++;
                return null;
            }, cancellationToken);

    private async Task<WorkTaskDto> ChangeAsync<TInput>(Guid actor, Guid taskId, UserRole requiredRole,
        string operation, Guid? requestId, TInput input, Func<WorkTask, Account, DateTimeOffset, Task<WorkflowAudit?>> change,
        CancellationToken cancellationToken)
    {
        var user = await access.RequireAsync(actor, cancellationToken, requiredRole);
        if (requestId == Guid.Empty)
            throw WorkflowRules.Invalid("requestId", "Укажите идентификатор команды.");

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted,
            cancellationToken);

        var employeeId = await Scoped(db.Set<WorkTask>().AsNoTracking(), user).Where(task => task.Id == taskId)
            .Select(task => (Guid?)task.EmployeeId).SingleOrDefaultAsync(cancellationToken)
            ?? throw WorkflowRules.Missing();

        // Separate receipt locking covers simultaneous retries for different tasks by the same manager.
        if (requestId.HasValue)
        {
            var key = $"workflow:{actor:D}:{operation}:{requestId.Value:D}";
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        }
        await LockEmployeeAsync(employeeId, cancellationToken);

        // Apply the scope again after the lock so concurrent reassignments are observed.
        var task = await Scoped(Details(), user).SingleOrDefaultAsync(task => task.Id == taskId,
            cancellationToken) ?? throw WorkflowRules.Missing();

        RequestReceipt? receipt = null;
        if (requestId.HasValue)
        {
            var fingerprint = Convert.ToHexString(SHA256.HashData(
                JsonSerializer.SerializeToUtf8Bytes(new { taskId, input })));
            receipt = await db.RequestReceipts.FindAsync([actor, operation, requestId.Value], cancellationToken);
            if (receipt is not null)
            {
                if (receipt.Fingerprint != fingerprint)
                    throw WorkflowRules.Conflict("request_conflict", "Этот идентификатор уже использован для другой команды.");

                var replay = JsonSerializer.Deserialize<WorkTaskDto>(receipt.Response)
                    ?? throw new InvalidOperationException("The saved workflow response is missing.");
                await transaction.CommitAsync(cancellationToken);
                return replay;
            }

            receipt = new RequestReceipt
            {
                ActorId = actor, Operation = operation, RequestId = requestId.Value, Fingerprint = fingerprint
            };
        }

        var now = Now();
        var previousStatus = task.Status;
        var previousTimer = task.TimerState;
        if (await change(task, user, now) is { } audit)
        {
            db.Audit.Add(new AuditEntry
            {
                ActorId = user.Id, OccurredAt = now, Area = "workflow", Action = audit.Action,
                Target = taskId.ToString("D"),
                Details = JsonSerializer.Serialize(new
                {
                    taskId, requestId, intervalId = audit.IntervalId, reportId = audit.ReportId,
                    revision = audit.Revision, reason = audit.Reason,
                    transition = new
                    {
                        fromStatus = previousStatus.ToString(), toStatus = task.Status.ToString(),
                        fromTimer = previousTimer.ToString(), toTimer = task.TimerState.ToString()
                    }
                })
            });
        }
        task.Version++;
        var result = Snapshot(task, now);
        if (receipt is not null)
        {
            receipt.Response = JsonSerializer.Serialize(result);
            db.RequestReceipts.Add(receipt);
        }
        await SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private sealed record WorkflowAudit(string Action, Guid? IntervalId = null, Guid? ReportId = null,
        int? Revision = null, string? Reason = null);

    private IQueryable<WorkTask> Details() => db.Set<WorkTask>().Include(task => task.Employee)
        .Include(task => task.Intervals).Include(task => task.Reports).AsSplitQuery();

    private IQueryable<WorkTask> Scoped(IQueryable<WorkTask> query, Account user) => user.Role switch
    {
        UserRole.Employee => query.Where(task => task.EmployeeId == user.Id),
        UserRole.Manager => query.Where(task => task.Employee.ManagerId == user.Id),
        UserRole.Director => query.Where(task => task.Status == WorkStatus.Accepted && task.Employee.DepartmentId != null
            && (task.Employee.DepartmentId == user.DepartmentId || db.DepartmentAccess.Any(scope =>
                scope.DirectorId == user.Id && scope.DepartmentId == task.Employee.DepartmentId))),
        _ => query.Where(_ => false)
    };

    private Task LockEmployeeAsync(Guid id, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT \"Id\" FROM \"Accounts\" WHERE \"Id\" = {id} FOR UPDATE",
            cancellationToken);

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw WorkflowRules.Conflict("stale_version", "Запись уже изменилась. Обновите данные и повторите действие.");
        }
    }

    private DateTimeOffset Now() => ToDatabasePrecision(clock.GetUtcNow());

    private static DateTimeOffset ToDatabasePrecision(DateTimeOffset value)
    {
        var ticks = value.UtcTicks;
        return new DateTimeOffset(ticks - ticks % 10, TimeSpan.Zero);
    }

    private static WorkTaskDto Snapshot(WorkTask task, DateTimeOffset now, string? employeeName = null)
    {
        var intervals = task.Intervals.OrderBy(interval => interval.Start).ThenBy(interval => interval.Id)
            .Select(interval => new IntervalDto(interval.Id, interval.Start, interval.End, interval.Version)).ToArray();
        var activeSince = intervals.SingleOrDefault(interval => interval.End is null)?.Start;
        var timer = new TimerDto(task.TimerState, now, activeSince,
            WorkflowRules.ClosedTicks(task) / TimeSpan.TicksPerSecond);
        var reports = task.Reports.OrderBy(report => report.Revision).Select(report => new ReportDto(report.Id,
            report.Revision, report.Text, report.Link, report.SubmittedAt, report.Decision, report.Comment,
            report.ReviewerName, report.ReviewedAt)).ToArray();

        return new WorkTaskDto(task.Id, task.EmployeeId, employeeName ?? task.Employee.DisplayName,
            task.Title, task.Description, task.ExpectedResult, task.ScaleVersionId, task.Coefficient, task.Status,
            task.Version, timer, task.AcceptedAt, task.ActualHours, task.WeightedHours, intervals, reports);
    }
}
