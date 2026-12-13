using System.Net.Http;
using Justice.Contracts;

namespace Justice.Desktop.Services;

internal sealed class StatisticsApi(JusticeHttpClient transport)
{
    public async Task<StatisticsDto> GetStatisticsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        return ApiResponseMapping.Statistics(await transport.SendAsync<V1Statistics>(
                HttpMethod.Get,
                $"/api/v1/statistics?startDate={from:yyyy-MM-dd}&endDate={to:yyyy-MM-dd}",
                null,
                null,
                cancellationToken));
    }

    public async Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var result = new List<PaymentDto>();
        int page = 1;
        while (true)
        {
            var pageResult = await transport.SendAsync<PageResult<V1Payment>>(
                HttpMethod.Get,
                $"/api/v1/payments?startDate={from:yyyy-MM-dd}&endDate={to:yyyy-MM-dd}&page={page}&pageSize=100",
                null,
                null,
                cancellationToken);
            foreach (var payment in pageResult.Items)
            {
                var history = new List<PaymentRevisionDto>();
                foreach (var revision in payment.Revisions)
                {
                    var version = revision.Version == payment.Version ? payment : await transport.SendAsync<V1Payment>(HttpMethod.Get, $"/api/v1/payments/{payment.Id}?revision={revision.Version}", null, null, cancellationToken);
                    history.Add(new(
                            version.Version,
                            version.Salary,
                            version.Bonus,
                            version.Reason,
                            version.CreatedAt,
                            version.AuthorId.ToString(),
                            ApiResponseMapping.Statistics(version.StatisticsSnapshot)));
                }

                result.Add(new(payment.Id, payment.EmployeeId, "", payment.StartDate, payment.EndDate, history.Single(revision => revision.Version == payment.Version), history));
            }

            if (page * 100 >= pageResult.Total)
            {
                break;
            }

            page++;
        }

        return result;
    }
}
