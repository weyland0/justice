using System.Data;
using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Tasks;

/// <summary>Отправляет версии отчетов и сохраняет результаты проверки менеджером.</summary>
public sealed class TaskReportService(JusticeDb db, TaskMutationExecutor executor)
{
    public Task<WorkTaskDto> SubmitAsync(
        Guid actor,
        Guid taskId,
        SubmitReportRequest input,
        CancellationToken cancellationToken = default)
    {
        return executor.ExecuteAsync(
            actor,
            taskId,
            UserRole.Employee,
            "submit_report",
            input.RequestId,
            input,
            (task, user, now) =>
            {
                var text = WorkflowRules.RequiredText(input.Text, "text", "Результат", 8000);
                var link = WorkflowRules.OptionalLink(input.Link);
                WorkflowRules.CheckVersion(task.Version, input.Version);
                var nextStatus = WorkTaskState.For(task.Status).Submit(task);
                var report = new WorkReport
                {
                    Id = Guid.NewGuid(),
                    TaskId = task.Id,
                    Revision = (task.Reports.MaxBy(report => report.Revision)?.Revision ?? 0) + 1,
                    SubmittedBy = user.Id,
                    Text = text,
                    Link = link,
                    SubmittedAt = now,
                    IntervalsSnapshotJson = JsonSerializer.Serialize(task.Intervals.OrderBy(x => x.Start).Select(x => new IntervalDto(x.Id, x.Start, x.End, x.Version)).ToArray())
                };
                task.Reports.Add(report);
                db.Set<WorkReport>().Add(report);
                task.Status = nextStatus;
                task.TimerState = TimerState.Finished;
                return Task.FromResult<WorkflowAudit?>(new("report_submitted", ReportId: report.Id, Revision: report.Revision));
            },
            cancellationToken);
    }

    public Task<WorkTaskDto> ReviewAsync(
        Guid actor,
        Guid taskId,
        ReviewReportRequest input,
        CancellationToken cancellationToken = default)
    {
        return executor.ExecuteAsync(
            actor,
            taskId,
            UserRole.Manager,
            "review_report",
            input.RequestId,
            input,
            (task, manager, now) =>
            {
                if (!Enum.IsDefined(input.Decision))
                {
                    throw WorkflowRules.Invalid("decision", "Неизвестное решение по отчёту.");
                }

                var comment = input.Comment?.Trim();
                if (input.Decision == ReviewDecision.Return || !string.IsNullOrEmpty(comment))
                {
                    comment = WorkflowRules.RequiredText(comment, "comment", "Комментарий", 2000);
                }

                WorkflowRules.CheckVersion(task.Version, input.Version);
                var report = WorkTaskState.For(task.Status).Review(task, manager, input, comment, now);
                var action = input.Decision == ReviewDecision.Accept ? "report_accepted" : "report_returned";
                return Task.FromResult<WorkflowAudit?>(new(action, ReportId: report.Id, Revision: report.Revision, Reason: report.Comment));
            },
            cancellationToken);
    }
}
