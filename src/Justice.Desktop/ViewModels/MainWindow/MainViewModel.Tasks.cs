using Justice.Contracts;

namespace Justice.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    public IReadOnlyList<TaskFilter> Filters
    {
        get;
    }
    public IReadOnlyList<TaskItem> TaskItems
    {
        get => taskItems; private set => Set(ref taskItems, value);
    }
    public TaskItem? SelectedTask
    {
        get => selectedTask; set => Set(ref selectedTask, value);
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
    public IReadOnlyList<ReportItem> Reports => Detail?.Reports.OrderByDescending(item => item.Revision).Select(item => new ReportItem(item)).ToArray() ?? [];
    public string DetailStatus => Detail is { } task ? Display.Status(task.Status) : "";
    public string? LastComment => Detail is { Status: WorkStatus.ChangesRequested } task ? task.Reports.OrderByDescending(item => item.Revision).FirstOrDefault()?.Comment : null;
    public bool HasComment => !string.IsNullOrWhiteSpace(LastComment);

    public Task LoadSelectionAsync()
    {
        if (!Ready || SelectedTask is not { } selected)
        {
            return Task.CompletedTask;
        }

        return RunAsync(() => LoadTaskAsync(selected.Task.Id));
    }

    private async Task RefreshTasksCoreAsync(Guid? preferredId)
    {
        var items = await api.ListTasksAsync(lifetime.Token);
        allTasks = items.Select(item => new TaskItem(item)).ToArray();
        FilterTasks();
        SelectedTask = TaskItems.FirstOrDefault(item => item.Task.Id == preferredId) ?? TaskItems.FirstOrDefault(item => item.Task.Timer.State == TimerState.Running) ?? TaskItems.FirstOrDefault();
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

    private void FilterTasks()
    {
        TaskItems = SelectedFilter.Status is { } status ? allTasks.Where(item => item.Task.Status == status).ToArray() : allTasks;
    }

    private void SetDetail(WorkTaskDto? task)
    {
        var previous = Detail;
        var taskChanged = previous?.Id != task?.Id;
        if (taskChanged || task?.Status == WorkStatus.ChangesRequested && previous?.Status != WorkStatus.ChangesRequested)
        {
            var latestReport = task is { Status: WorkStatus.ChangesRequested } ? task.Reports.OrderByDescending(item => item.Revision).FirstOrDefault() : null;
            ReportText = latestReport?.Text ?? "";
            ReportLink = latestReport?.Link ?? "";
            ReportTextError = null;
            ReportLinkError = null;
        }

        timerAge.Restart();
        Detail = task;
        Notify(
            nameof(HasDetail),
            nameof(DetailStatus),
            nameof(TimerStatus),
            nameof(TimerTime),
            nameof(Intervals),
            nameof(Reports),
            nameof(HasIntervals),
            nameof(HasReports),
            nameof(HasAcceptedHours),
            nameof(HasComment),
            nameof(LastComment),
            nameof(CanEditReport),
            nameof(HasActiveTimer));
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
}
