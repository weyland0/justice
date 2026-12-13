using Justice.Contracts;
using Justice.Web.Application.Accounts;
using Justice.Web.Application.Common;
using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;
using static Justice.Web.Api.ApiRequest;

namespace Justice.Web.Api.Users;

internal static class UsersEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/users", ListAsync);
        api.MapPost("/users", CreateAsync);
        api.MapPut("/users/{id}/access", UpdateAccessAsync);
        api.MapGet("/departments", DepartmentsAsync);
    }

    private static async Task<PageResult<V1User>> ListAsync(HttpContext httpContext, IAccounts accounts, CancellationToken cancellationToken)
    {
        var users = await accounts.ListAccountsAsync(CurrentUserId(httpContext), cancellationToken);
        if (httpContext.Request.Query["status"].FirstOrDefault() is { } s)
        {
            users = users.Where(u => u.Status == V1Mapping.Access(s)).ToArray();
        }

        return Paginate(httpContext.Request, users.Select(V1Mapping.User).ToArray());
    }

    private static async Task<IResult> CreateAsync(
        V1UserCreate input,
        HttpContext httpContext,
        MutationExecutor mutations,
        AccountsService accounts,
        CancellationToken cancellationToken)
    {
        async Task<V1User> ApplyChangeAsync()
        {
            return V1Mapping.User(await accounts.CreateAsync(
                    CurrentUserId(httpContext),
                    new(
                        input.Name,
                        input.Login,
                        input.InitialPassword,
                        input.Roles.Select(V1Mapping.Role).ToArray(),
                        input.DepartmentId,
                        input.ManagerId,
                        input.AllowedDepartmentIds),
                    cancellationToken));
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.users.create",
            input,
            UserRole.Administrator,
            null,
            null,
            ApplyChangeAsync,
            201,
            cancellationToken);
        return ToHttpResponse(outcome);
    }

    private static async Task<IResult> UpdateAccessAsync(
        Guid id,
        V1AccessEdit input,
        HttpContext httpContext,
        MutationExecutor mutations,
        AccountsService accounts,
        JusticeDb db,
        CancellationToken cancellationToken)
    {
        async Task<V1User> ApplyChangeAsync()
        {
            var roles = input.Roles.Select(V1Mapping.Role).ToArray();
            await accounts.UpdateAsync(
                CurrentUserId(httpContext),
                id,
                new(V1Mapping.Access(input.Status), roles.FirstOrDefault(), input.DepartmentId, input.ManagerId)
                {
                    Version = input.Version,
                    Reason = input.Reason,
                    Roles = roles,
                    AllowedDepartmentIds = input.AllowedDepartmentIds
                },
                cancellationToken);
            return V1Mapping.User(await accounts.DtoAsync(await db.Accounts.AsNoTracking().SingleAsync(x => x.Id == id, cancellationToken), cancellationToken));
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.users.access",
            new
            {
                id,
                input = input
            },
            UserRole.Administrator,
            "user",
            id,
            ApplyChangeAsync,
            cancellationToken: cancellationToken);
        return ToHttpResponse(outcome);
    }

    private static async Task<PageResult<DepartmentDto>> DepartmentsAsync(HttpContext httpContext, IAccounts accounts, CancellationToken cancellationToken)
    {
        return Paginate(httpContext.Request, await accounts.ListDepartmentsAsync(CurrentUserId(httpContext), cancellationToken));
    }
}
