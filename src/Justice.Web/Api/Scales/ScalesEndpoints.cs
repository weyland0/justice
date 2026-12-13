using Justice.Contracts;
using Justice.Web.Application.Common;
using Justice.Web.Application.Scales;
using Microsoft.EntityFrameworkCore;
using static Justice.Web.Api.ApiRequest;

namespace Justice.Web.Api.Scales;

internal static class ScalesEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/scales", ListAsync);
        api.MapPost("/scales", CreateAsync);
        api.MapPut("/scales/{id}", UpdateAsync);
        api.MapPost("/scales/{id}/approve", ApproveAsync);
    }

    private static async Task<PageResult<V1Scale>> ListAsync(HttpContext httpContext, IScales scales, CancellationToken cancellationToken)
    {
        return Paginate(httpContext.Request, (await scales.ListScalesAsync(CurrentUserId(httpContext), cancellationToken)).Select(V1Mapping.Scale).ToArray());
    }

    private static async Task<IResult> CreateAsync(
        V1ScaleInput input,
        HttpContext httpContext,
        MutationExecutor mutations,
        ScaleService scales,
        CancellationToken cancellationToken)
    {
        async Task<V1Scale> ApplyChangeAsync()
        {
            return V1Mapping.Scale(await scales.SaveDefinitionAsync(
                    CurrentUserId(httpContext),
                    null,
                    new(input.Name, input.AttributeDefinitions, input.Rules),
                    cancellationToken));
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.scales.create",
            input,
            UserRole.Director,
            null,
            null,
            ApplyChangeAsync,
            201,
            cancellationToken);
        return ToHttpResponse(outcome);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        V1ScaleInput input,
        HttpContext httpContext,
        MutationExecutor mutations,
        ScaleService scales,
        CancellationToken cancellationToken)
    {
        async Task<V1Scale> ApplyChangeAsync()
        {
            return V1Mapping.Scale(await scales.SaveDefinitionAsync(
                    CurrentUserId(httpContext),
                    id,
                    new(
                        input.Name,
                        input.AttributeDefinitions,
                        input.Rules,
                        input.Version ?? throw V1Mapping.Invalid("version")),
                    cancellationToken));
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.scales.edit",
            new
            {
                id,
                input = input
            },
            UserRole.Director,
            "scale",
            id,
            ApplyChangeAsync,
            cancellationToken: cancellationToken);
        return ToHttpResponse(outcome);
    }

    private static async Task<IResult> ApproveAsync(
        Guid id,
        V1ScaleApprove input,
        HttpContext httpContext,
        MutationExecutor mutations,
        ScaleService scales,
        CancellationToken cancellationToken)
    {
        async Task<V1Scale> ApplyChangeAsync()
        {
            return V1Mapping.Scale(await scales.PublishScaleAsync(
                    CurrentUserId(httpContext),
                    id,
                    new(input.EffectiveFromUtc ?? default)
                    {
                        Version = input.Version
                    },
                    cancellationToken));
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.scales.approve",
            new
            {
                id,
                input = input
            },
            UserRole.Director,
            "scale",
            id,
            ApplyChangeAsync,
            cancellationToken: cancellationToken);
        return ToHttpResponse(outcome);
    }
}
