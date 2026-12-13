using Justice.Contracts;

namespace Justice.Desktop.Services;

public interface IJusticeApi
{
    Task RegisterAsync(RegistrationRequest request, CancellationToken cancellationToken);
    Task<UserDto> SignInAsync(LoginRequest request, CancellationToken cancellationToken);
    Task SignOutAsync(CancellationToken cancellationToken);
    void ClearSession();
    Task<IReadOnlyList<WorkTaskDto>> ListTasksAsync(CancellationToken cancellationToken);
    Task<WorkTaskDto> GetTaskAsync(Guid id, CancellationToken cancellationToken);
    Task<WorkTaskDto> ChangeTimerAsync(Guid id, TimerCommandRequest request, CancellationToken cancellationToken);
    Task<WorkTaskDto> SubmitReportAsync(Guid id, SubmitReportRequest request, CancellationToken cancellationToken);
    Task<StatisticsDto> GetStatisticsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task ChangePasswordAsync(PasswordRequest request, CancellationToken cancellationToken);
}
