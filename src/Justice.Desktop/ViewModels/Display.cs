using System.Globalization;
using Justice.Contracts;

namespace Justice.Desktop.ViewModels;

public sealed record TaskFilter(string Label, WorkStatus? Status);
public sealed record TaskItem(WorkTaskDto Task)
{
    public string Status => Display.Status(Task.Status);
}

public sealed record IntervalItem(IntervalDto Interval)
{
    public string Start => Display.LocalDate(Interval.Start);
    public string End => Interval.End is { } end ? Display.LocalDate(end) : "Идёт учёт";
}

public sealed record ReportItem(ReportDto Report)
{
    public string Title => $"Версия {Report.Revision} · {Display.LocalDate(Report.SubmittedAt)} · {Decision}";
    public string Decision => Report.Decision switch
    {
        ReviewDecision.Accept => "Принят",
        ReviewDecision.Return => "Возвращён",
        _ => "На проверке"
    };
    public string SentIntervals => string.Join("; ", Report.IntervalsSnapshot.Select(i => $"{Display.LocalDate(i.Start)} — {(i.End is { } e ? Display.LocalDate(e) : "открыт")}"));
    public string CheckedIntervals => string.Join("; ", Report.ReviewedIntervals.Select(i => $"{Display.LocalDate(i.Start)} — {(i.End is { } e ? Display.LocalDate(e) : "открыт")}"));
    public string Result => Report.ReviewedAt is { } reviewedAt ? $"{Decision} · {Report.ReviewerName} · {Display.LocalDate(reviewedAt)}" : Decision;
}

public sealed record StatisticsItem(StatisticsRow Row)
{
    public string AcceptedAt => Display.LocalDate(Row.AcceptedAt);
}

public sealed record PaymentItem(PaymentDto Payment)
{
    public string Period => $"{Payment.From:dd.MM.yyyy} — {Payment.To:dd.MM.yyyy}";
    public string Salary => Display.Amount(Payment.Current.Salary);
    public string Bonus => Payment.Current.Bonus is { } bonus ? Display.Amount(bonus) : "—";
    public IReadOnlyList<PaymentRevisionItem> Revisions => Payment.History.Append(Payment.Current).DistinctBy(version => version.Version).OrderByDescending(version => version.Version)
    .Select(version => new PaymentRevisionItem(version)).ToArray();
}

public sealed record PaymentRevisionItem(PaymentRevisionDto Revision)
{
    public string Title => $"Редакция {Revision.Version} · {Display.LocalDate(Revision.SavedAt)}";
    public string Salary => Display.Amount(Revision.Salary);
    public string Bonus => Revision.Bonus is { } bonus ? Display.Amount(bonus) : "—";
    public string Statistics => $"{Revision.Statistics.TaskCount} задач, " + $"{Display.Hours(Revision.Statistics.ActualHours)} ч фактических, " + $"{Display.Hours(Revision.Statistics.WeightedHours)} ч взвешенных";
}

internal static class Display
{
    public static string Timezone { get; set; } = "Europe/Moscow";

    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    public static string Status(WorkStatus status)
    {
        return status switch
        {
            WorkStatus.Assigned => "Назначена",
            WorkStatus.InProgress => "В работе",
            WorkStatus.InReview => "На проверке",
            WorkStatus.ChangesRequested => "На доработке",
            WorkStatus.Accepted => "Принята",
            _ => "Неизвестный статус"
        };
    }

    public static string LocalDate(DateTimeOffset date)
    {
        return TimeZoneInfo.ConvertTime(date, TimeZoneInfo.FindSystemTimeZoneById(Timezone)).ToString("dd.MM.yyyy HH:mm:ss zzz", Russian);
    }

    public static string Amount(decimal value)
    {
        return value.ToString("N2", Russian);
    }

    public static string Hours(decimal value)
    {
        return value.ToString("0.##", Russian);
    }
}
