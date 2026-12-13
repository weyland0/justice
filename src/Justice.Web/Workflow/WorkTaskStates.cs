using Justice.Contracts;
using Justice.Web.Data;

namespace Justice.Web.Workflow;

internal interface IWorkTaskState
{
    WorkStatus Track(TimerState timer, TimerAction action);
    WorkStatus Submit(WorkTask task);
    WorkReport Review(
        WorkTask task,
        Account manager,
        ReviewReportRequest input,
        string? comment,
        DateTimeOffset now);
    void CheckCanCorrect();
}

internal abstract class WorkTaskState : IWorkTaskState
{
    private static readonly IWorkTaskState Assigned = new AssignedState();
    private static readonly IWorkTaskState InProgress = new InProgressState();
    private static readonly IWorkTaskState InReview = new InReviewState();
    private static readonly IWorkTaskState ChangesRequested = new ChangesRequestedState();
    private static readonly IWorkTaskState Accepted = new AcceptedState();
    public static IWorkTaskState For(WorkStatus status)
    {
        return status switch
        {
            WorkStatus.Assigned => Assigned,
            WorkStatus.InProgress => InProgress,
            WorkStatus.InReview => InReview,
            WorkStatus.ChangesRequested => ChangesRequested,
            WorkStatus.Accepted => Accepted,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Неизвестный статус задачи.")
        };
    }

    public WorkStatus Track(TimerState timer, TimerAction action)
    {
        WorkflowRules.CheckTimerAction(timer, action);
        return TrackAllowed();
    }

    protected virtual WorkStatus TrackAllowed()
    {
        throw WorkflowRules.Conflict("timer_state", "Команда недоступна в текущем состоянии задачи.");
    }

    public virtual WorkStatus Submit(WorkTask task)
    {
        throw ReportUnavailable();
    }

    public virtual WorkReport Review(
        WorkTask task,
        Account manager,
        ReviewReportRequest input,
        string? comment,
        DateTimeOffset now)
    {
        throw ReviewUnavailable();
    }

    public virtual void CheckCanCorrect()
    {
    }

    protected static JusticeException ReportUnavailable()
    {
        return WorkflowRules.Conflict("report_state", "Завершите открытый интервал перед отправкой отчёта.");
    }

    protected static JusticeException ReviewUnavailable()
    {
        return WorkflowRules.Conflict("review_state", "Текущая версия отчёта недоступна для проверки.");
    }

    private sealed class AssignedState : WorkTaskState
    {
        protected override WorkStatus TrackAllowed()
        {
            return WorkStatus.InProgress;
        }
    }

    private abstract class WorkingState(WorkStatus status) : WorkTaskState
    {
        protected override WorkStatus TrackAllowed()
        {
            return status;
        }

        public override WorkStatus Submit(WorkTask task)
        {
            return task.Intervals.Any(interval => interval.End is null) ? throw ReportUnavailable() : WorkStatus.InReview;
        }
    }

    private sealed class InProgressState() : WorkingState(WorkStatus.InProgress);
    private sealed class ChangesRequestedState() : WorkingState(WorkStatus.ChangesRequested);
    private sealed class InReviewState : WorkTaskState
    {
        public override WorkReport Review(
            WorkTask task,
            Account manager,
            ReviewReportRequest input,
            string? comment,
            DateTimeOffset now)
        {
            var report = task.Reports.MaxBy(report => report.Revision);
            if (report is null || report.Id != input.ReportId || report.Decision.HasValue || task.Intervals.Any(interval => interval.End == null))
            {
                throw ReviewUnavailable();
            }

            report.Decision = input.Decision;
            report.Comment = string.IsNullOrEmpty(comment) ? null : comment;
            report.ReviewedBy = manager.Id;
            report.ReviewerName = manager.DisplayName;
            report.ReviewedAt = now;
            report.ReviewedIntervalsJson = System.Text.Json.JsonSerializer.Serialize(task.Intervals.OrderBy(x => x.Start).Select(x => new IntervalDto(x.Id, x.Start, x.End, x.Version)).ToArray());
            if (input.Decision == ReviewDecision.Accept)
            {
                var milliseconds = WorkflowRules.ClosedTicks(task) / TimeSpan.TicksPerMillisecond;
                var hours = milliseconds / 3600000m;
                task.ActualMilliseconds = milliseconds;
                task.WeightedMilliseconds = milliseconds * task.Coefficient;
                task.Status = WorkStatus.Accepted;
                task.AcceptedReportId = report.Id;
                task.AcceptedAt = now;
                task.ActualHours = hours;
                task.WeightedHours = hours * task.Coefficient;
            }
            else
            {
                task.Status = WorkStatus.ChangesRequested;
                task.TimerState = TimerState.Idle;
            }

            return report;
        }
    }

    private sealed class AcceptedState : WorkTaskState
    {
        public override void CheckCanCorrect()
        {
            throw WorkflowRules.Conflict("accepted_task", "Трудозатраты принятой задачи зафиксированы.");
        }
    }
}
