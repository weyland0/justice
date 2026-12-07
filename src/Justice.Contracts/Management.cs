namespace Justice.Contracts;

public sealed record ScaleOptionDto(Guid Id, string Novelty, string Qualification, decimal Coefficient);
public sealed record ScaleDto(Guid Id, string Name, DateTimeOffset? EffectiveAt,
    IReadOnlyList<ScaleOptionDto> Options);
public sealed record ScaleOptionInput(string Novelty, string Qualification, decimal Coefficient);
public sealed record CreateScaleRequest(string Name, IReadOnlyList<ScaleOptionInput> Options);
public sealed record PublishScaleRequest(DateTimeOffset EffectiveAt);
public sealed record PeriodQuery(DateOnly From, DateOnly To, Guid? EmployeeId = null, Guid? DepartmentId = null);
public sealed record StatisticsRow(Guid TaskId, Guid EmployeeId, string EmployeeName, string Title,
    DateTimeOffset AcceptedAt, decimal ActualHours, decimal WeightedHours, Guid? ReportId);
public sealed record StatisticsDto(DateOnly From, DateOnly To, int TaskCount, decimal ActualHours,
    decimal WeightedHours, IReadOnlyList<StatisticsRow> Tasks);
public sealed record SavePaymentRequest(Guid EmployeeId, DateOnly From, DateOnly To, decimal Salary,
    decimal? Bonus, string Reason, long? Version, Guid RequestId);
public sealed record PaymentRevisionDto(long Version, decimal Salary, decimal? Bonus, string Reason,
    DateTimeOffset SavedAt, string AuthorName, StatisticsDto Statistics);
public sealed record PaymentDto(Guid Id, Guid EmployeeId, string EmployeeName, DateOnly From, DateOnly To,
    PaymentRevisionDto Current, IReadOnlyList<PaymentRevisionDto> History);

public interface IManagement
{
    Task<ScaleDto> ActiveScaleAsync(Guid actor, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ScaleDto>> ListScalesAsync(Guid actor, CancellationToken cancellationToken = default);
    Task<ScaleDto> CreateScaleAsync(Guid actor, CreateScaleRequest input, CancellationToken cancellationToken = default);
    Task<ScaleDto> PublishScaleAsync(Guid actor, Guid scaleId, PublishScaleRequest input, CancellationToken cancellationToken = default);
    Task<StatisticsDto> StatisticsAsync(Guid actor, PeriodQuery input, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PaymentDto>> ListPaymentsAsync(Guid actor, PeriodQuery input, CancellationToken cancellationToken = default);
    Task<PaymentDto> SavePaymentAsync(Guid actor, SavePaymentRequest input, CancellationToken cancellationToken = default);
}
