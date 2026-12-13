using System.Data;
using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Tasks;

internal static class TaskMapping
{
    public static WorkTaskDto ToDto(WorkTask task, DateTimeOffset now, string? employeeName = null)
    {
        var intervals = task.Intervals.OrderBy(interval => interval.Start).ThenBy(interval => interval.Id)
        .Select(interval => new IntervalDto(interval.Id, interval.Start, interval.End, interval.Version)).ToArray();
        var activeSince = intervals.SingleOrDefault(interval => interval.End is null)?.Start;
        var timer = new TimerDto(task.TimerState, now, activeSince, WorkflowRules.ClosedTicks(task) / TimeSpan.TicksPerSecond);
        var reports = task.Reports.OrderBy(report => report.Revision)
        .Select(report => new ReportDto(
                report.Id,
                report.Revision,
                report.Text,
                report.Link,
                report.SubmittedAt,
                report.Decision,
                report.Comment,
                report.ReviewerName,
                report.ReviewedAt)
        {
            TaskId = task.Id,
            SenderId = report.SubmittedBy,
            ReviewerId = report.ReviewedBy,
            IntervalsSnapshot = JsonSerializer.Deserialize<IntervalDto[]>(report.IntervalsSnapshotJson) ?? [],
            ReviewedIntervals = JsonSerializer.Deserialize<IntervalDto[]>(report.ReviewedIntervalsJson) ?? []
        }).ToArray();
        return new WorkTaskDto(
            task.Id,
            task.EmployeeId,
            employeeName ?? task.Employee.DisplayName,
            task.Title,
            task.Description,
            task.ExpectedResult,
            task.ScaleVersionId,
            task.Coefficient,
            task.Status,
            task.Version,
            timer,
            task.AcceptedAt,
            task.ActualHours,
            task.WeightedHours,
            intervals,
            reports)
        {
            CreatedAt = task.CreatedAt,
            Attributes = JsonSerializer.Deserialize<Dictionary<string, string>>(task.AttributesJson) ?? [],
            ActualMilliseconds = task.ActualMilliseconds ?? 0,
            WeightedMilliseconds = task.WeightedMilliseconds ?? 0
        };
    }
}
