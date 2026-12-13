namespace Justice.Contracts;

public sealed record ScaleOptionDto(Guid Id, string Novelty, string Qualification, decimal Coefficient)
{
    public Dictionary<string, string> Attributes { get; init; } = [];
}
public sealed record ScaleDto(Guid Id, string Name, DateTimeOffset? EffectiveAt,
    IReadOnlyList<ScaleOptionDto> Options)
{
    public long Version { get; init; } = 1;
    public Guid AuthorId
    {
        get; init;
    }
    public DateTimeOffset? ApprovedAt
    {
        get; init;
    }
    public IReadOnlyList<AttributeDefinition> AttributeDefinitions { get; init; } = [];
}
public sealed record ScaleOptionInput(string Novelty, string Qualification, decimal Coefficient);
public sealed record CreateScaleRequest(string Name, IReadOnlyList<ScaleOptionInput> Options);
public sealed record PublishScaleRequest(DateTimeOffset EffectiveAt)
{
    public long Version { get; init; } = 1;
}
public sealed record AttributeValue(string Code, string Name);
public sealed record AttributeDefinition(string Code, string Name, IReadOnlyList<AttributeValue> Values);
public sealed record ScaleRule(Dictionary<string, string> Attributes, decimal Coefficient);
public sealed record ScaleDefinitionRequest(string Name, IReadOnlyList<AttributeDefinition> AttributeDefinitions, IReadOnlyList<ScaleRule> Rules, long Version = 1);
public sealed record PeriodQuery(DateOnly From, DateOnly To, Guid? EmployeeId = null, Guid? DepartmentId = null);
public sealed record StatisticsRow(Guid TaskId, Guid EmployeeId, string EmployeeName, string Title,
    DateTimeOffset AcceptedAt, decimal ActualHours, decimal WeightedHours, Guid? ReportId)
{
    public long Version
    {
        get; init;
    }
    public decimal Coefficient
    {
        get; init;
    }
    public long ActualMilliseconds
    {
        get; init;
    }
    public decimal WeightedMilliseconds
    {
        get; init;
    }
}
public sealed record StatisticsDto(DateOnly From, DateOnly To, int TaskCount, decimal ActualHours,
    decimal WeightedHours, IReadOnlyList<StatisticsRow> Tasks)
{
    public string Timezone { get; init; } = "Europe/Moscow";
    public string Revision { get; init; } = "";
    public long ActualMilliseconds
    {
        get; init;
    }
    public decimal WeightedMilliseconds
    {
        get; init;
    }
}
public sealed record SavePaymentRequest(Guid EmployeeId, DateOnly From, DateOnly To, decimal Salary,
    decimal? Bonus, string Reason, long? Version, Guid RequestId)
{
    public string StatisticsRevision { get; init; } = "";
}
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
