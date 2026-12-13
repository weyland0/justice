using Justice.Contracts;

namespace Justice.Web.Api;

public static class V1Mapping
{
    public static string Role(UserRole x)
    {
        return x switch
        {
            UserRole.Employee => "EXECUTOR",
            UserRole.Manager => "MANAGER",
            UserRole.Administrator => "ADMIN",
            UserRole.Director => "HEAD",
            _ => throw Invalid("roles")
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
            _ => throw Invalid("roles")
        };
    }

    public static AccountStatus Access(string x)
    {
        return x switch
        {
            "PENDING" => AccountStatus.Pending,
            "ACTIVE" => AccountStatus.Active,
            "REJECTED" => AccountStatus.Rejected,
            "BLOCKED" => AccountStatus.Blocked,
            _ => throw Invalid("status")
        };
    }

    public static string Access(AccountStatus x)
    {
        return x.ToString().ToUpperInvariant();
    }

    public static string Status(WorkStatus x)
    {
        return x switch
        {
            WorkStatus.Assigned => "ASSIGNED",
            WorkStatus.InProgress => "WORKING",
            WorkStatus.InReview => "REVIEW",
            WorkStatus.ChangesRequested => "REWORK",
            WorkStatus.Accepted => "ACCEPTED",
            _ => throw Invalid("status")
        };
    }

    public static WorkStatus Status(string x)
    {
        return x switch
        {
            "ASSIGNED" => WorkStatus.Assigned,
            "WORKING" => WorkStatus.InProgress,
            "REVIEW" => WorkStatus.InReview,
            "REWORK" => WorkStatus.ChangesRequested,
            "ACCEPTED" => WorkStatus.Accepted,
            _ => throw Invalid("status")
        };
    }

    public static JusticeException Invalid(string field)
    {
        return new(400, "VALIDATION", "Недопустимое значение.", field);
    }

    public static V1User User(UserDto u)
    {
        return new(
            u.Id,
            u.Version,
            u.DisplayName,
            u.Login,
            Access(u.Status),
            u.Roles.Select(Role).ToArray(),
            u.DepartmentId,
            u.ManagerId,
            u.AllowedDepartmentIds);
    }

    public static V1Task Task(WorkTaskDto t)
    {
        return new(
            t.Id,
            t.Version,
            t.Title,
            t.Description,
            t.ExpectedResult,
            t.EmployeeId,
            t.Attributes,
            t.CreatedAt,
            Status(t.Status),
            t.ScaleVersionId,
            t.Coefficient,
            t.AcceptedAt,
            t.Intervals.SingleOrDefault(i => i.End == null)?.Id);
    }

    public static V1Interval Interval(IntervalDto i, WorkTaskDto t)
    {
        return new(i.Id, t.Id, t.EmployeeId, i.Version, i.Start, i.End);
    }

    public static V1Report Report(ReportDto r, WorkTaskDto t)
    {
        return new(
            r.Id,
            t.Id,
            r.Revision,
            r.Text,
            r.Link,
            r.SubmittedAt,
            r.SenderId,
            r.IntervalsSnapshot.Select(i => Interval(i, t)).ToArray());
    }

    public static V1TaskDetail Detail(WorkTaskDto t, IReadOnlyList<V1Audit> audit)
    {
        return new(
            Task(t),
            t.Intervals.Select(i => Interval(i, t)).ToArray(),
            t.Reports.Select(r => Report(r, t)).ToArray(),
            t.Reports.Where(r => r.Decision != null)
            .Select(r => new V1Review(
                    r.Id,
                    r.ReviewerId!.Value,
                    r.Decision == ReviewDecision.Accept ? "ACCEPT" : "RETURN",
                    r.Comment,
                    r.ReviewedAt!.Value,
                    r.ReviewedIntervals.Select(i => Interval(i, t)).ToArray())).ToArray(),
            audit,
            t.Timer.ServerNow);
    }

    public static V1Statistics Statistics(StatisticsDto s)
    {
        return new(
            s.From,
            s.To,
            s.Timezone,
            s.Revision,
            s.TaskCount,
            s.ActualMilliseconds,
            s.WeightedMilliseconds,
            s.ActualHours,
            s.WeightedHours,
            s.Tasks
            .Select(t => new V1StatisticRow(t.TaskId, t.EmployeeId, t.AcceptedAt, t.Coefficient, t.ActualMilliseconds, t.WeightedMilliseconds)).ToArray());
    }

    public static V1Scale Scale(ScaleDto s)
    {
        return new(
            s.Id,
            s.Version,
            s.Name,
            s.EffectiveAt == null ? "Проект" : "Утверждена",
            s.AttributeDefinitions,
            s.Options.Select(o => new ScaleRule(o.Attributes, o.Coefficient)).ToArray(),
            s.AuthorId,
            s.ApprovedAt,
            s.EffectiveAt);
    }
}
