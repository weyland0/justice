using System.Text.Json;
using Justice.Contracts;

namespace Justice.Desktop.Services;

internal static class ApiResponseMapping
{
    public static WorkStatus Status(string x)
    {
        return x switch
        {
            "ASSIGNED" => WorkStatus.Assigned,
            "WORKING" => WorkStatus.InProgress,
            "REVIEW" => WorkStatus.InReview,
            "REWORK" => WorkStatus.ChangesRequested,
            "ACCEPTED" => WorkStatus.Accepted,
            _ => throw new JsonException("Неизвестный статус")
        };
    }

    public static UserRole Role(string x)
    {
        return x switch
        {
            "EXECUTOR" => UserRole.Employee,
            "MANAGER" => UserRole.Manager,
            "ADMIN" => UserRole.Administrator,
            "HEAD" => UserRole.Director,
            _ => throw new JsonException("Неизвестная роль")
        };
    }

    public static WorkTaskDto Summary(V1Task t)
    {
        return new(
            t.Id,
            t.EmployeeId,
            "",
            t.Title,
            t.Description,
            t.ExpectedResult,
            t.ScaleId,
            t.Coefficient,
            Status(t.Status),
            t.Version,
            new(
                t.ActiveIntervalId != null ? TimerState.Running : Status(t.Status) == WorkStatus.Assigned ? TimerState.Idle : TimerState.Paused,
                DateTimeOffset.UtcNow,
                null,
                0),
            t.AcceptedAt,
            null,
            null,
            [],
            [])
        {
            CreatedAt = t.CreatedAt,
            Attributes = t.Attributes
        };
    }

    public static WorkTaskDto Detail(V1TaskDetail d)
    {
        var t = d.Task;
        var intervals = d.Intervals.Select(x => new IntervalDto(x.Id, x.StartUtc, x.EndUtc, x.Version)).ToArray();
        var closed = intervals.Sum(x => x.End is { } e ? (e - x.Start).Ticks : 0L);
        var report = d.Reports
        .Select(r =>
            {
                var review = d.Reviews.SingleOrDefault(x => x.ReportId == r.Id);
                return new ReportDto(
                    r.Id,
                    r.Number,
                    r.Text,
                    r.Link,
                    r.SentAt,
                    review == null ? null : review.Decision == "ACCEPT" ? ReviewDecision.Accept : ReviewDecision.Return,
                    review?.Comment,
                    review?.ManagerId.ToString(),
                    review?.ReviewedAt)
                {
                    TaskId = t.Id,
                    SenderId = r.SenderId,
                    ReviewerId = review?.ManagerId,
                    IntervalsSnapshot = r.IntervalsSnapshot.Select(x => new IntervalDto(x.Id, x.StartUtc, x.EndUtc, x.Version)).ToArray(),
                    ReviewedIntervals = review?.ReviewedIntervals.Select(x => new IntervalDto(x.Id, x.StartUtc, x.EndUtc, x.Version)).ToArray() ?? []
                };
            }).ToArray();
        var active = intervals.SingleOrDefault(x => x.End == null);
        var state = active != null ? TimerState.Running : Status(t.Status) == WorkStatus.Assigned ? TimerState.Idle : TimerState.Paused;
        return Summary(t) with
        {
            Timer = new(state, d.ServerNow, active?.Start, closed / TimeSpan.TicksPerSecond),
            Intervals = intervals,
            Reports = report,
            ActualHours = t.AcceptedAt != null ? closed / (decimal)TimeSpan.TicksPerHour : null,
            WeightedHours = t.AcceptedAt != null ? closed / (decimal)TimeSpan.TicksPerHour * t.Coefficient : null,
            ActualMilliseconds = closed / TimeSpan.TicksPerMillisecond,
            WeightedMilliseconds = closed / (decimal)TimeSpan.TicksPerMillisecond * t.Coefficient
        };
    }

    public static StatisticsDto Statistics(V1Statistics s)
    {
        return new(
            s.StartDate,
            s.EndDate,
            s.TaskCount,
            s.ActualHours,
            s.WeightedHours,
            s.Tasks
            .Select(t => new StatisticsRow(
                    t.TaskId,
                    t.EmployeeId,
                    "",
                    t.TaskId.ToString(),
                    t.AcceptedAt,
                    t.ActualMilliseconds / 3600000m,
                    t.WeightedMilliseconds / 3600000m,
                    null)
            {
                ActualMilliseconds = t.ActualMilliseconds,
                WeightedMilliseconds = t.WeightedMilliseconds,
                Coefficient = t.Coefficient
            }).ToArray())
        {
            Timezone = s.Timezone,
            Revision = s.Revision,
            ActualMilliseconds = s.ActualMilliseconds,
            WeightedMilliseconds = s.WeightedMilliseconds
        };
    }
}
