using System.Net.Http;
using Justice.Contracts;

namespace Justice.Desktop.Services;

public sealed class JusticeApi : IJusticeApi
{
    private readonly SessionTokenStore tokens;
    private readonly AuthenticationApi authentication;
    private readonly TaskApi tasks;
    private readonly StatisticsApi statistics;
    public JusticeApi(HttpClient http)
    {
        tokens = new SessionTokenStore();
        var transport = new JusticeHttpClient(http, tokens);
        authentication = new AuthenticationApi(transport, tokens);
        tasks = new TaskApi(transport);
        statistics = new StatisticsApi(transport);
    }

    public Task RegisterAsync(RegistrationRequest request, CancellationToken cancellationToken)
    {
        return authentication.RegisterAsync(request, cancellationToken);
    }

    public Task<UserDto> SignInAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        return authentication.SignInAsync(request, cancellationToken);
    }

    public Task SignOutAsync(CancellationToken cancellationToken)
    {
        return authentication.SignOutAsync(cancellationToken);
    }

    public void ClearSession()
    {
        tokens.Clear();
    }

    public Task<IReadOnlyList<WorkTaskDto>> ListTasksAsync(CancellationToken cancellationToken)
    {
        return tasks.ListTasksAsync(cancellationToken);
    }

    public Task<WorkTaskDto> GetTaskAsync(Guid id, CancellationToken cancellationToken)
    {
        return tasks.GetTaskAsync(id, cancellationToken);
    }

    public Task<WorkTaskDto> ChangeTimerAsync(Guid id, TimerCommandRequest request, CancellationToken cancellationToken)
    {
        return tasks.ChangeTimerAsync(id, request, cancellationToken);
    }

    public Task<WorkTaskDto> SubmitReportAsync(Guid id, SubmitReportRequest request, CancellationToken cancellationToken)
    {
        return tasks.SubmitReportAsync(id, request, cancellationToken);
    }

    public Task<StatisticsDto> GetStatisticsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        return statistics.GetStatisticsAsync(from, to, cancellationToken);
    }

    public Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        return statistics.GetPaymentsAsync(from, to, cancellationToken);
    }

    public Task ChangePasswordAsync(PasswordRequest request, CancellationToken cancellationToken)
    {
        return authentication.ChangePasswordAsync(request, cancellationToken);
    }
}
