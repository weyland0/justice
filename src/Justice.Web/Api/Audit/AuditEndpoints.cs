using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using static Justice.Web.Api.ApiRequest;

namespace Justice.Web.Api.Audit;

internal static class AuditEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/audit", ListAsync);
    }

    private static async Task<PageResult<V1Audit>> ListAsync(
        HttpContext httpContext,
        AuditQueries queries,
        IAccess access,
        CancellationToken cancellationToken)
    {
        await access.RequireAsync(
            CurrentUserId(httpContext),
            cancellationToken,
            UserRole.Administrator,
            UserRole.Manager,
            UserRole.Director);
        return Paginate(httpContext.Request, await queries.AuditAsync(
                CurrentUserId(httpContext),
                httpContext.Request.Query["objectType"].FirstOrDefault(),
                OptionalId(httpContext, "objectId"),
                OptionalUtcInstant(httpContext, "fromUtc"),
                OptionalUtcInstant(httpContext, "toUtc"),
                cancellationToken));
    }
}
