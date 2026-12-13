using Justice.Contracts;

namespace Justice.Desktop.ViewModels;

public sealed partial class MainViewModel
{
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

    public void RefreshTimerDisplay()
    {
        if (HasActiveTimer)
        {
            Notify(nameof(TimerTime));
        }
    }

    private bool CanControlTimer(TimerAction action)
    {
        if (!Ready || HasPending || Detail is not { } task || task.Status is WorkStatus.InReview or WorkStatus.Accepted)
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

    private UiCommand CreateTimerCommand(TimerAction action)
    {
        return CreateCommand(() => RunAsync(async () =>
                {
                    if (Detail is { } task)
                    {
                        var request = new TimerCommandRequest(action, Guid.NewGuid())
                        {
                            Version = task.Version,
                            IntervalId = task.Intervals.SingleOrDefault(x => x.End == null)?.Id
                        };
                        SetPending(new PendingAction(task.Id, task.Title, token => api.ChangeTimerAsync(task.Id, request, token), IsReport: false));
                        await SendPendingAsync(retry: false);
                    }
                }), () => CanControlTimer(action));
    }
}
