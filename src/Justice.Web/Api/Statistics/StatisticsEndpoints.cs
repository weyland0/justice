using Justice.Contracts;
using Microsoft.EntityFrameworkCore;
using static Justice.Web.Api.ApiRequest;

namespace Justice.Web.Api.Statistics;

internal static class StatisticsEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/statistics", GetAsync);
    }

    private static async Task<V1Statistics> GetAsync(HttpContext httpContext, StatisticsQueries queries, CancellationToken cancellationToken)
    {
        return V1Mapping.Statistics(await queries.StatisticsAsync(
                CurrentUserId(httpContext),
                RequiredDate(httpContext, "startDate"),
                RequiredDate(httpContext, "endDate"),
                OptionalId(httpContext, "departmentId"),
                OptionalIds(httpContext, "employeeIds"),
                cancellationToken));
    }
}
