using System.Security.Cryptography;
using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Data;
using Justice.Web.Infrastructure.Time;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Statistics;

/// <summary>Собирает принятые задачи за период и суммирует точные трудозатраты до округления.</summary>
public sealed class StatisticsService(JusticeDb db, IAccess access, CompanyTime companyTime, StatisticsScope scope) : IStatistics
{
    public async Task<StatisticsDto> StatisticsAsync(Guid actor, PeriodQuery input, CancellationToken cancellationToken = default)
    {
        PeriodRules.Validate(input.From, input.To);
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager, UserRole.Director);
        var employees = await scope.ResolveAsync(user, input, cancellationToken);
        return await ReadForEmployeesAsync(employees, input, cancellationToken);
    }

    public async Task<StatisticsDto> FilteredStatisticsAsync(Guid actor, PeriodQuery input, Guid[]? ids, CancellationToken cancellationToken)
    {
        PeriodRules.Validate(input.From, input.To);
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager, UserRole.Director);
        var employees = await scope.ResolveAsync(user, input, cancellationToken);
        if (ids != null)
        {
            employees = employees.Where(x => ids.Contains(x.Id));
        }

        return await ReadForEmployeesAsync(employees, input, cancellationToken);
    }

    internal async Task<StatisticsDto> ReadForEmployeesAsync(IQueryable<Account> employees, PeriodQuery input, CancellationToken cancellationToken)
    {
        var startUtc = companyTime.StartOfDay(input.From);
        var endUtc = companyTime.StartOfDay(input.To);
        var tasks = await (
            from task in db.Set<WorkTask>().AsNoTracking()
            join employee in employees on task.EmployeeId equals employee.Id
            where task.Status == WorkStatus.Accepted && task.AcceptedAt >= startUtc && task.AcceptedAt < endUtc
            orderby task.AcceptedAt, task.Id
            select new StatisticsRow(
                task.Id,
                employee.Id,
                employee.DisplayName,
                task.Title,
                task.AcceptedAt!.Value,
                task.ActualHours!.Value,
                task.WeightedHours!.Value,
                task.AcceptedReportId)
            {
                Version = task.Version,
                Coefficient = task.Coefficient,
                ActualMilliseconds = task.ActualMilliseconds ?? 0,
                WeightedMilliseconds = task.WeightedMilliseconds ?? 0
            }

        )
        .ToListAsync(cancellationToken);
        var actual = tasks.Sum(x => x.ActualMilliseconds);
        var weighted = tasks.Sum(x => x.WeightedMilliseconds);
        var revision = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            input.From,
            input.To,
            timezone = companyTime.Zone.Id,
            rows = tasks.OrderBy(x => x.TaskId)
                        .Select(x => new
                        {
                            x.TaskId,
                            x.EmployeeId,
                            x.Version,
                            x.AcceptedAt,
                            x.Coefficient,
                            x.ActualMilliseconds,
                            x.WeightedMilliseconds
                        }).ToArray()
        })));
        return new StatisticsDto(
            input.From,
            input.To,
            tasks.Count,
            RoundHours(actual / 3600000m),
            RoundHours(weighted / 3600000m),
            tasks)
        {
            Timezone = companyTime.Zone.Id,
            Revision = revision,
            ActualMilliseconds = actual,
            WeightedMilliseconds = weighted
        };
    }

    private static decimal RoundHours(decimal hours)
    {
        return Math.Round(hours, 2, MidpointRounding.AwayFromZero);
    }
}
