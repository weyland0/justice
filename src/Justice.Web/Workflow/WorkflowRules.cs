using Justice.Contracts;

namespace Justice.Web.Workflow;

internal static class WorkflowRules
{
    public static string RequiredText(string? value, string field, string label, int max)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > max)
            throw Invalid(field, $"Поле «{label}» должно содержать от 1 до {max} символов.");
        if (trimmed.Contains('\0'))
            throw Invalid(field, $"Поле «{label}» содержит недопустимый символ.");
        return trimmed;
    }

    public static string? OptionalLink(string? value)
    {
        var link = value?.Trim();
        if (string.IsNullOrEmpty(link))
            return null;

        if (link.Length > 2048 || link.Contains('\0') || !Uri.TryCreate(link, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || string.IsNullOrWhiteSpace(uri.Host))
        {
            throw Invalid("link", "Укажите адрес HTTP или HTTPS длиной до 2048 символов.");
        }

        return link;
    }

    public static void CheckVersion(long actual, long expected)
    {
        if (actual != expected)
            throw Conflict("stale_version", "Запись уже изменилась. Обновите данные и повторите действие.");
    }

    public static void CheckCanTrack(WorkTask task, TimerAction action)
    {
        if (!Enum.IsDefined(action))
            throw Invalid("action", "Неизвестная команда таймера.");

        var valid = action switch
        {
            TimerAction.Start => task.TimerState == TimerState.Idle,
            TimerAction.Resume => task.TimerState == TimerState.Paused,
            TimerAction.Pause => task.TimerState == TimerState.Running,
            TimerAction.Finish => task.TimerState is TimerState.Running or TimerState.Paused,
            _ => false
        };

        if (!valid || task.Status is WorkStatus.InReview or WorkStatus.Accepted)
            throw Conflict("timer_state", "Команда недоступна в текущем состоянии задачи.");
    }

    public static long ClosedTicks(WorkTask task) =>
        task.Intervals.Sum(interval => interval.End is { } end ? (end - interval.Start).Ticks : 0L);

    public static JusticeException Invalid(string field, string message) =>
        new(400, "validation", message, field);

    public static JusticeException Conflict(string code, string message) =>
        new(409, code, message);

    public static JusticeException Missing() =>
        new(404, "not_found", "Задача или исполнитель не найдены.");
}
