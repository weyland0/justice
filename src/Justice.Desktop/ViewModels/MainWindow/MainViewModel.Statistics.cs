using Justice.Contracts;

namespace Justice.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    public DateTime? PeriodFrom
    {
        get; set;
    }
    public DateTime? PeriodTo
    {
        get; set;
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

    private Task LoadStatisticsAsync()
    {
        return RunAsync(async () =>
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
    }

    private Task OpenStatisticTaskAsync()
    {
        return RunAsync(async () =>
            {
                if (SelectedStatistic is { } row)
                {
                    WorkspaceTab = 0;
                    SelectedFilter = Filters[0];
                    await RefreshTasksCoreAsync(row.Row.TaskId);
                }
            });
    }
}
