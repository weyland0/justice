using Justice.Contracts;

namespace Justice.Desktop.ViewModels;

public sealed partial class MainViewModel
{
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
    public bool CanEditReport => Detail is { Status: WorkStatus.InProgress or WorkStatus.ChangesRequested };

    private bool CanSubmit()
    {
        return Ready && !HasPending && CanEditReport && !HasActiveTimer;
    }

    private Task SubmitAsync()
    {
        return RunAsync(async () =>
            {
                if (Detail is not { } task)
                {
                    return;
                }

                ReportTextError = null;
                ReportLinkError = null;
                var request = new SubmitReportRequest(ReportText, string.IsNullOrWhiteSpace(ReportLink) ? null : ReportLink, task.Version, Guid.NewGuid());
                SetPending(new PendingAction(task.Id, task.Title, token => api.SubmitReportAsync(task.Id, request, token), IsReport: true));
                await SendPendingAsync(retry: false);
            });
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
}
