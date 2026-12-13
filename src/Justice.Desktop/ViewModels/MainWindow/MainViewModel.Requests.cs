using System.Net.Http;
using System.Text.Json;
using Justice.Contracts;

namespace Justice.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    public bool HasPending => pending is not null;
    public string PendingMessage => pending is { } action ? $"Сервер не подтвердил действие по задаче «{action.TaskTitle}». Обновите карточку или повторите запрос." : "";

    private async Task SendPendingAsync(bool retry)
    {
        if (pending is not { } action)
        {
            return;
        }

        WorkTaskDto updated;
        try
        {
            updated = await action.Send(lifetime.Token);
        }
        catch (JusticeException exception) when (exception.StatusCode < 500)
        {
            SetPending(null);
            if (action.IsReport && Detail?.Id == action.TaskId)
            {
                SetReportFieldError(exception.Error);
            }

            if (exception.StatusCode == 409 && Detail?.Id == action.TaskId)
            {
                await LoadTaskAsync(action.TaskId);
            }

            throw;
        }

        SetPending(null);
        ApplyMutation(updated);
        if (action.IsReport && Detail?.Id == action.TaskId)
        {
            ReportText = "";
            ReportLink = "";
        }

        if (retry)
        {
            // A replay can return the original response after another session has updated the task.
            var latest = await api.GetTaskAsync(action.TaskId, lifetime.Token);
            ApplyMutation(latest);
        }

        ShowMessage(action.IsReport ? "Отчёт отправлен на проверку." : "Состояние учёта обновлено.");
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        RefreshCommands();
        ShowMessage(null);
        try
        {
            await action();
        }
        catch (JusticeException exception)
        {
            if (exception.StatusCode == 401 && IsSignedIn)
            {
                ClearWorkspace();
                ShowMessage("Сеанс закончился. Войдите снова.", true);
                return;
            }

            ShowMessage(exception.Message, true);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        catch (OperationCanceledException)
        {
            ShowMessage("Сервер не ответил вовремя. Проверьте подключение и повторите запрос.", true);
        }
        catch (HttpRequestException)
        {
            ShowMessage("Связь с сервером недоступна. Проверьте адрес, подключение и сертификат HTTPS.", true);
        }
        catch (JsonException)
        {
            ShowMessage("Сервер вернул непонятный ответ. Проверьте совместимость сборок.", true);
        }
        finally
        {
            IsBusy = false;
            RefreshCommands();
        }
    }

    private void SetPending(PendingAction? action)
    {
        pending = action;
        Notify(nameof(HasPending), nameof(PendingMessage));
        RefreshCommands();
    }

    private sealed record PendingAction(
        Guid TaskId,
        string TaskTitle,
        Func<CancellationToken, Task<WorkTaskDto>> Send,
        bool IsReport);
}
