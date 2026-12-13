using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows.Input;
using Justice.Contracts;
using Justice.Desktop.Services;

namespace Justice.Desktop.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IJusticeApi api;
    private readonly CancellationTokenSource lifetime = new();
    private readonly List<UiCommand> commands = [];
    private readonly Stopwatch timerAge = new();
    private IReadOnlyList<TaskItem> allTasks = [];
    private IReadOnlyList<TaskItem> taskItems = [];
    private TaskItem? selectedTask;
    private WorkTaskDto? detail;
    private TaskFilter selectedFilter;
    private UserDto? user;
    private bool isBusy;
    private string? message;
    private bool isError;
    private int authTab;
    private int workspaceTab;
    private string reportText = "";
    private string reportLink = "";
    private string? reportTextError;
    private string? reportLinkError;
    private StatisticsDto? statistics;
    private IReadOnlyList<StatisticsItem> statisticsItems = [];
    private IReadOnlyList<PaymentItem> payments = [];
    private StatisticsItem? selectedStatistic;
    private PendingAction? pending;

    public MainViewModel(IJusticeApi api, Uri endpoint)
    {
        this.api = api;
        Endpoint = endpoint;
        Filters =
        [
            new("Все", null), new("Назначена", WorkStatus.Assigned),
            new("В работе", WorkStatus.InProgress), new("На проверке", WorkStatus.InReview),
            new("На доработке", WorkStatus.ChangesRequested), new("Принята", WorkStatus.Accepted)
        ];
        selectedFilter = Filters[0];
        var today = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(Display.Timezone)).DateTime;
        PeriodFrom = new DateTime(today.Year, today.Month, 1);
        PeriodTo = PeriodFrom.Value.AddMonths(1);

        RefreshCommand = CreateCommand(() => RunAsync(() => RefreshTasksCoreAsync(Detail?.Id)), () => Ready);
        StartCommand = CreateTimerCommand(TimerAction.Start);
        PauseCommand = CreateTimerCommand(TimerAction.Pause);
        ResumeCommand = CreateTimerCommand(TimerAction.Resume);
        FinishCommand = CreateTimerCommand(TimerAction.Finish);
        SubmitCommand = CreateCommand(SubmitAsync, CanSubmit);
        RetryCommand = CreateCommand(() => RunAsync(() => SendPendingAsync(retry: true)), () => Ready && pending is not null);
        SignOutCommand = CreateCommand(SignOutAsync, () => IsSignedIn && !IsBusy);
        StatisticsCommand = CreateCommand(LoadStatisticsAsync, () => Ready);
        OpenStatisticTaskCommand = CreateCommand(OpenStatisticTaskAsync, () => Ready && selectedStatistic is not null);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public Uri Endpoint
    {
        get;
    }
    public string LoginName { get; set; } = "";
    public string RegistrationName { get; set; } = "";
    public string RegistrationLogin { get; set; } = "";
    public bool RequirePasswordChange => user?.RequirePasswordChange == true;
    public string NewPassword { get; set; } = "";
    public string PasswordConfirmation { get; set; } = "";
    public async Task ChangePasswordAsync(string oldPassword, string newPassword, string confirmation) => await RunAsync(async () => { await api.ChangePasswordAsync(new(oldPassword, newPassword, confirmation), lifetime.Token); ClearWorkspace(); ShowMessage("Пароль изменён. Войдите снова."); });
    public DateTime? PeriodFrom
    {
        get; set;
    }
    public DateTime? PeriodTo
    {
        get; set;
    }
    public IReadOnlyList<TaskFilter> Filters
    {
        get;
    }
    public ICommand RefreshCommand
    {
        get;
    }
    public ICommand StartCommand
    {
        get;
    }
    public ICommand PauseCommand
    {
        get;
    }
    public ICommand ResumeCommand
    {
        get;
    }
    public ICommand FinishCommand
    {
        get;
    }
    public ICommand SubmitCommand
    {
        get;
    }
    public ICommand RetryCommand
    {
        get;
    }
    public ICommand SignOutCommand
    {
        get;
    }
    public ICommand StatisticsCommand
    {
        get;
    }
    public ICommand OpenStatisticTaskCommand
    {
        get;
    }

    public bool IsSignedIn => user is not null;
    public string UserName => user?.DisplayName ?? "";
    public bool IsBusy
    {
        get => isBusy; private set => Set(ref isBusy, value);
    }
    public bool IsError
    {
        get => isError; private set => Set(ref isError, value);
    }
    public string? Message
    {
        get => message; private set => Set(ref message, value);
    }
    public bool HasMessage => !string.IsNullOrEmpty(Message);
    public bool HasPending => pending is not null;
    public string PendingMessage => pending is { } action
        ? $"Сервер не подтвердил действие по задаче «{action.TaskTitle}». Обновите карточку или повторите запрос."
        : "";

    public int AuthTab
    {
        get => authTab; set => Set(ref authTab, value);
    }
    public int WorkspaceTab
    {
        get => workspaceTab; set => Set(ref workspaceTab, value);
    }
    public string ReportText
    {
        get => reportText; set => Set(ref reportText, value);
    }
    public string ReportLink
    {
        get => reportLink; set => Set(ref reportLink, value);
    }
    public string? ReportTextError
    {
        get => reportTextError; private set => Set(ref reportTextError, value);
    }
    public string? ReportLinkError
    {
        get => reportLinkError; private set => Set(ref reportLinkError, value);
    }
    public StatisticsDto? Statistics
    {
        get => statistics; private set => Set(ref statistics, value);
    }
    public IReadOnlyList<StatisticsItem> StatisticsItems
    {
        get => statisticsItems; private set => Set(ref statisticsItems, value);
    }
    public IReadOnlyList<PaymentItem> Payments
    {
        get => payments; private set => Set(ref payments, value);
    }
    public bool HasLoadedPeriod => Statistics is not null;
    public bool NoPayments => HasLoadedPeriod && Payments.Count == 0;
    public IReadOnlyList<TaskItem> TaskItems
    {
        get => taskItems; private set => Set(ref taskItems, value);
    }
    public TaskItem? SelectedTask
    {
        get => selectedTask; set => Set(ref selectedTask, value);
    }

    public StatisticsItem? SelectedStatistic
    {
        get => selectedStatistic;
        set
        {
            if (Set(ref selectedStatistic, value))
            {
                RefreshCommands();
            }
        }
    }

    public TaskFilter SelectedFilter
    {
        get => selectedFilter;
        set
        {
            if (!Set(ref selectedFilter, value))
            {
                return;
            }

            var detailId = detail?.Id;
            FilterTasks();
            SelectedTask = TaskItems.FirstOrDefault(item => item.Task.Id == detailId) ?? TaskItems.FirstOrDefault();
            if (SelectedTask is null)
            {
                SetDetail(null);
            }
        }
    }

    public WorkTaskDto? Detail
    {
        get => detail; private set => Set(ref detail, value);
    }
    public bool HasDetail => Detail is not null;
    public bool HasIntervals => Intervals.Count > 0;
    public bool HasReports => Reports.Count > 0;
    public bool HasAcceptedHours => Detail?.AcceptedAt is not null;
    public IReadOnlyList<IntervalItem> Intervals => Detail?.Intervals.Select(item => new IntervalItem(item)).ToArray() ?? [];
    public IReadOnlyList<ReportItem> Reports => Detail?.Reports.OrderByDescending(item => item.Revision)
        .Select(item => new ReportItem(item)).ToArray() ?? [];
    public string DetailStatus => Detail is { } task ? Display.Status(task.Status) : "";
    public string? LastComment => Detail is { Status: WorkStatus.ChangesRequested } task
        ? task.Reports.OrderByDescending(item => item.Revision).FirstOrDefault()?.Comment : null;
    public bool HasComment => !string.IsNullOrWhiteSpace(LastComment);
    public bool CanEditReport => Detail is { Status: WorkStatus.InProgress or WorkStatus.ChangesRequested };
    public bool HasActiveTimer => Detail?.Timer.State == TimerState.Running;
    public string TimerStatus => Detail?.Timer.State switch
    {
        TimerState.Running => "Идёт учёт",
        TimerState.Paused => "На паузе",
        TimerState.Finished => "Учёт завершён",
        _ => "Учёт не начат"
    };

    public string TimerTime
    {
        get
        {
            if (Detail is not { } task)
            {
                return "00:00:00";
            }

            var duration = TimeSpan.FromSeconds(task.Timer.AccumulatedSeconds);
            if (task.Timer is { State: TimerState.Running, ActiveSince: { } since })
            {
                var elapsedAtResponse = task.Timer.ServerNow - since;
                duration += TimeSpan.FromTicks(Math.Max(0, elapsedAtResponse.Ticks)) + timerAge.Elapsed;
            }

            return $"{(long)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}";
        }
    }

    private bool Ready => IsSignedIn && !IsBusy && !RequirePasswordChange;

    public Task SignInAsync(string password) => RunAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(LoginName) || string.IsNullOrEmpty(password))
        {
            ShowMessage("Введите логин и пароль.", true);
            return;
        }

        user = await api.SignInAsync(new LoginRequest(LoginName.Trim(), password), lifetime.Token);
        if (!user.Roles.Contains(UserRole.Employee))
        {
            try
            {
                await api.SignOutAsync(lifetime.Token);
            }
            finally
            {
                ClearWorkspace();
            }

            ShowMessage("Windows-приложение доступно исполнителям. Для других ролей используйте веб-приложение.", true);
            return;
        }

        Notify(nameof(IsSignedIn), nameof(UserName), nameof(RequirePasswordChange));
        if (user.RequirePasswordChange)
        {
            WorkspaceTab = 2;
            ShowMessage("Смените временный пароль в разделе смены пароля.");
            return;
        }
        await RefreshTasksCoreAsync(null);
    });

    public Task RegisterAsync(string password, string confirmation) => RunAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(RegistrationLogin) || string.IsNullOrWhiteSpace(RegistrationName) ||
            string.IsNullOrEmpty(password))
        {
            ShowMessage("Для регистрации заполните имя, логин и пароль.", true);
            return;
        }

        await api.RegisterAsync(new RegistrationRequest(RegistrationLogin.Trim(), RegistrationName.Trim(), password) { PasswordConfirmation = confirmation },
            lifetime.Token);
        LoginName = RegistrationLogin.Trim();
        RegistrationName = "";
        RegistrationLogin = "";
        Notify(nameof(LoginName), nameof(RegistrationName), nameof(RegistrationLogin));
        AuthTab = 0;
        ShowMessage("Заявка отправлена. После подтверждения администратором войдите в Justice.");
    });

    public Task LoadSelectionAsync()
    {
        if (!Ready || SelectedTask is not { } selected)
        {
            return Task.CompletedTask;
        }

        return RunAsync(() => LoadTaskAsync(selected.Task.Id));
    }

    public void RefreshTimerDisplay()
    {
        if (HasActiveTimer)
        {
            Notify(nameof(TimerTime));
        }
    }

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
        api.ClearSession();
    }

    private Task SignOutAsync() => RunAsync(async () =>
    {
        await api.SignOutAsync(lifetime.Token);
        ClearWorkspace();
        ShowMessage("Вы вышли из Justice.");
    });

    private async Task RefreshTasksCoreAsync(Guid? preferredId)
    {
        var items = await api.ListTasksAsync(lifetime.Token);
        allTasks = items.Select(item => new TaskItem(item)).ToArray();
        FilterTasks();
        SelectedTask = TaskItems.FirstOrDefault(item => item.Task.Id == preferredId)
            ?? TaskItems.FirstOrDefault(item => item.Task.Timer.State == TimerState.Running)
            ?? TaskItems.FirstOrDefault();

        if (SelectedTask is { } selected)
        {
            await LoadTaskAsync(selected.Task.Id);
        }
        else
        {
            SetDetail(null);
        }
    }

    private async Task LoadTaskAsync(Guid id)
    {
        if (Detail?.Id != id)
        {
            SetDetail(null);
        }

        SetDetail(await api.GetTaskAsync(id, lifetime.Token));
    }

    private void FilterTasks() => TaskItems = SelectedFilter.Status is { } status
        ? allTasks.Where(item => item.Task.Status == status).ToArray()
        : allTasks;

    private void SetDetail(WorkTaskDto? task)
    {
        var previous = Detail;
        var taskChanged = previous?.Id != task?.Id;
        if (taskChanged || task?.Status == WorkStatus.ChangesRequested && previous?.Status != WorkStatus.ChangesRequested)
        {
            var latestReport = task is { Status: WorkStatus.ChangesRequested }
                ? task.Reports.OrderByDescending(item => item.Revision).FirstOrDefault()
                : null;
            ReportText = latestReport?.Text ?? "";
            ReportLink = latestReport?.Link ?? "";
            ReportTextError = null;
            ReportLinkError = null;
        }

        timerAge.Restart();
        Detail = task;
        Notify(nameof(HasDetail), nameof(DetailStatus), nameof(TimerStatus), nameof(TimerTime), nameof(Intervals),
            nameof(Reports), nameof(HasIntervals), nameof(HasReports), nameof(HasAcceptedHours),
            nameof(HasComment), nameof(LastComment), nameof(CanEditReport), nameof(HasActiveTimer));
        RefreshCommands();
    }

    private void ApplyMutation(WorkTaskDto task)
    {
        var selectedId = SelectedTask?.Task.Id;
        allTasks = allTasks.Select(item => item.Task.Id == task.Id ? new TaskItem(task) : item).ToArray();
        FilterTasks();
        SelectedTask = TaskItems.FirstOrDefault(item => item.Task.Id == selectedId);

        if (Detail?.Id == task.Id)
        {
            SetDetail(task);
        }
    }

    private bool CanControlTimer(TimerAction action)
    {
        if (!Ready || HasPending || Detail is not { } task ||
            task.Status is WorkStatus.InReview or WorkStatus.Accepted)
        {
            return false;
        }

        return action switch
        {
            TimerAction.Start => task.Timer.State is TimerState.Idle or TimerState.Finished,
            TimerAction.Pause => task.Timer.State == TimerState.Running,
            TimerAction.Resume => task.Timer.State is TimerState.Paused or TimerState.Finished,
            TimerAction.Finish => task.Timer.State == TimerState.Running,
            _ => false
        };
    }

    private UiCommand CreateTimerCommand(TimerAction action) => CreateCommand(() => RunAsync(async () =>
    {
        if (Detail is { } task)
        {
            var request = new TimerCommandRequest(action, Guid.NewGuid()) { Version = task.Version, IntervalId = task.Intervals.SingleOrDefault(x => x.End == null)?.Id };
            SetPending(new PendingAction(task.Id, task.Title,
                token => api.ChangeTimerAsync(task.Id, request, token), IsReport: false));
            await SendPendingAsync(retry: false);
        }
    }), () => CanControlTimer(action));

    private bool CanSubmit() => Ready && !HasPending && CanEditReport && !HasActiveTimer;

    private Task SubmitAsync() => RunAsync(async () =>
    {
        if (Detail is not { } task)
        {
            return;
        }

        ReportTextError = null;
        ReportLinkError = null;
        var request = new SubmitReportRequest(ReportText, string.IsNullOrWhiteSpace(ReportLink) ? null : ReportLink,
            task.Version, Guid.NewGuid());
        SetPending(new PendingAction(task.Id, task.Title,
            token => api.SubmitReportAsync(task.Id, request, token), IsReport: true));
        await SendPendingAsync(retry: false);
    });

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

    private void SetReportFieldError(ApiError error)
    {
        if (string.Equals(error.Field, "text", StringComparison.OrdinalIgnoreCase))
        {
            ReportTextError = error.Message;
        }

        if (string.Equals(error.Field, "link", StringComparison.OrdinalIgnoreCase))
        {
            ReportLinkError = error.Message;
        }
    }

    private Task LoadStatisticsAsync() => RunAsync(async () =>
    {
        if (PeriodFrom is not { } start || PeriodTo is not { } end || start.Date >= end.Date)
        {
            ShowMessage("Укажите начало и конец периода. Конец должен быть позже начала.", true);
            return;
        }

        var from = DateOnly.FromDateTime(start);
        var to = DateOnly.FromDateTime(end);
        var statsTask = api.GetStatisticsAsync(from, to, lifetime.Token);
        var paymentTask = api.GetPaymentsAsync(from, to, lifetime.Token);
        await Task.WhenAll(statsTask, paymentTask);

        Statistics = await statsTask;
        StatisticsItems = Statistics.Tasks.Select(item => new StatisticsItem(item)).ToArray();
        Payments = (await paymentTask).Select(item => new PaymentItem(item)).ToArray();
        SelectedStatistic = null;
        Notify(nameof(HasLoadedPeriod), nameof(NoPayments));
    });

    private Task OpenStatisticTaskAsync() => RunAsync(async () =>
    {
        if (SelectedStatistic is { } row)
        {
            WorkspaceTab = 0;
            SelectedFilter = Filters[0];
            await RefreshTasksCoreAsync(row.Row.TaskId);
        }
    });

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

    private void ClearWorkspace()
    {
        api.ClearSession();
        SetPending(null);
        user = null;
        allTasks = [];
        TaskItems = [];
        SelectedTask = null;
        SelectedFilter = Filters[0];
        SetDetail(null);
        Statistics = null;
        StatisticsItems = [];
        Payments = [];
        SelectedStatistic = null;
        AuthTab = 0;
        WorkspaceTab = 0;
        Notify(nameof(IsSignedIn), nameof(UserName), nameof(HasLoadedPeriod), nameof(NoPayments));
    }

    private void SetPending(PendingAction? action)
    {
        pending = action;
        Notify(nameof(HasPending), nameof(PendingMessage));
        RefreshCommands();
    }

    private void ShowMessage(string? text, bool error = false)
    {
        IsError = error;
        Message = text;
        Notify(nameof(HasMessage));
    }

    private UiCommand CreateCommand(Func<Task> execute, Func<bool> enabled)
    {
        var command = new UiCommand(execute, enabled);
        commands.Add(command);
        return command;
    }

    private void RefreshCommands()
    {
        foreach (var command in commands)
        {
            command.Refresh();
        }
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string property = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Notify(property);
        return true;
    }

    private void Notify(params string[] properties)
    {
        foreach (var property in properties)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        }
    }

    private sealed record PendingAction(Guid TaskId, string TaskTitle,
        Func<CancellationToken, Task<WorkTaskDto>> Send, bool IsReport);
}
