using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Justice.Contracts;
using Justice.Desktop.Services;

namespace Justice.Desktop.ViewModels;

public sealed partial class MainViewModel : INotifyPropertyChanged, IDisposable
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
        Filters = [
            new("Все", null),
            new("Назначена", WorkStatus.Assigned),
            new("В работе", WorkStatus.InProgress),
            new("На проверке", WorkStatus.InReview),
            new("На доработке", WorkStatus.ChangesRequested),
            new("Принята", WorkStatus.Accepted)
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
    public int WorkspaceTab
    {
        get => workspaceTab; set => Set(ref workspaceTab, value);
    }
    private bool Ready => IsSignedIn && !IsBusy && !RequirePasswordChange;

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
        api.ClearSession();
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
}
