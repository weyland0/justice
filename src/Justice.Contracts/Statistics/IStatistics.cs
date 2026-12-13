namespace Justice.Contracts;

public interface IStatistics
{
    Task<StatisticsDto> StatisticsAsync(Guid actor, PeriodQuery input, CancellationToken cancellationToken = default);
}
