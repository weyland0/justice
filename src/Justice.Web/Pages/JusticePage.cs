using System.Globalization;
using Justice.Contracts;
using Justice.Web.Infrastructure.Authentication;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Justice.Web.Pages;

public abstract class JusticePage : PageModel
{
    protected Guid Actor => WebSession.Actor(User);

    protected void ShowError(JusticeException exception, string prefix = "Input")
    {
        var field = exception.Error.Field;
        var key = field is null ? string.Empty : string.IsNullOrEmpty(prefix) ? field : $"{prefix}.{field}";
        ModelState.AddModelError(key, exception.Message);
    }

    protected void Notice(string message)
    {
        TempData["Notice"] = message;
    }
}

public static class Display
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    public static string Role(UserRole role)
    {
        return role switch
        {
            UserRole.Employee => "Исполнитель",
            UserRole.Manager => "Менеджер",
            UserRole.Administrator => "Администратор",
            UserRole.Director => "Руководитель",
            _ => role.ToString()
        };
    }

    public static string Account(AccountStatus status)
    {
        return status switch
        {
            AccountStatus.Pending => "Ожидает подтверждения",
            AccountStatus.Active => "Активна",
            AccountStatus.Blocked => "Заблокирована",
            AccountStatus.Rejected => "Отклонена",
            _ => status.ToString()
        };
    }

    public static string Task(WorkStatus status)
    {
        return status switch
        {
            WorkStatus.Assigned => "Назначена",
            WorkStatus.InProgress => "В работе",
            WorkStatus.InReview => "На проверке",
            WorkStatus.ChangesRequested => "На доработке",
            WorkStatus.Accepted => "Принята",
            _ => status.ToString()
        };
    }

    public static string Timer(TimerState state)
    {
        return state switch
        {
            TimerState.Idle => "Учёт не начат",
            TimerState.Running => "Активный учёт",
            TimerState.Paused => "На паузе",
            TimerState.Finished => "Учёт завершён",
            _ => state.ToString()
        };
    }

    public static string Review(ReviewDecision? decision)
    {
        return decision switch
        {
            ReviewDecision.Return => "Возвращён",
            ReviewDecision.Accept => "Принят",
            _ => "Ожидает проверки"
        };
    }

    public static string Number(decimal value)
    {
        return value.ToString("0.##", Russian);
    }

    public static string Money(decimal value)
    {
        return value.ToString("N2", Russian) + " ₽";
    }

    public static string Date(DateOnly value)
    {
        return value.ToString("dd.MM.yyyy", Russian);
    }
}

public sealed class CompanyClock(IConfiguration configuration)
{
    public TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById(configuration["Justice:TimeZone"] ?? "Europe/Moscow");
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone).DateTime);

    public DateTimeOffset ToUtc(DateTime local)
    {
        return new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zone));
    }

    public string Format(DateTimeOffset? instant)
    {
        return instant is null ? "—" : TimeZoneInfo.ConvertTime(instant.Value, Zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    public string Input(DateTimeOffset? instant)
    {
        return instant is null ? "" : TimeZoneInfo.ConvertTime(instant.Value, Zone).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
    }
}
