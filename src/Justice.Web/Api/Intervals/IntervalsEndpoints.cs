using Justice.Contracts;
using Justice.Web.Application.Common;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;
using static Justice.Web.Api.ApiRequest;

namespace Justice.Web.Api.Intervals;

internal static class IntervalsEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPut("/intervals/{id}", CorrectAsync);
        api.MapPost("/intervals/{id}/close", CloseAsync);
    }

    private static async Task<IResult> CorrectAsync(
        Guid id,
        V1IntervalEdit input,
        HttpContext httpContext,
        MutationExecutor mutations,
        JusticeDb db,
        IWorkflow workflow,
        CancellationToken cancellationToken)
    {
        async Task<V1Interval> ApplyChangeAsync()
        {
            var tid = await db.Set<WorkInterval>().Where(x => x.Id == id).Select(x => x.TaskId).SingleAsync(cancellationToken);
            var t = await workflow.CorrectAsync(
                CurrentUserId(httpContext),
                tid,
                new(id, input.StartUtc, input.EndUtc, input.Reason, input.Version)
                {
                    RequestId = IdempotencyKey(httpContext)
                },
                cancellationToken);
            return V1Mapping.Interval(t.Intervals.Single(x => x.Id == id), t);
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.intervals.edit",
            new
            {
                id,
                input = input
            },
            UserRole.Manager,
            "interval",
            id,
            ApplyChangeAsync,
            cancellationToken: cancellationToken);
        return ToHttpResponse(outcome);
    }

    private static async Task<IResult> CloseAsync(
        Guid id,
        V1IntervalClose input,
        HttpContext httpContext,
        MutationExecutor mutations,
        JusticeDb db,
        IWorkflow workflow,
        CancellationToken cancellationToken)
    {
        async Task<V1Interval> ApplyChangeAsync()
        {
            var interval = await db.Set<WorkInterval>().AsNoTracking().SingleAsync(x => x.Id == id, cancellationToken);
            var t = await workflow.CorrectAsync(
                CurrentUserId(httpContext),
                interval.TaskId,
                new(id, interval.Start, input.EndUtc, input.Reason, input.Version)
                {
                    RequestId = IdempotencyKey(httpContext),
                    CloseOpen = true
                },
                cancellationToken);
            return V1Mapping.Interval(t.Intervals.Single(x => x.Id == id), t);
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.intervals.close",
            new
            {
                id,
                input = input
            },
            UserRole.Manager,
            "interval",
            id,
            ApplyChangeAsync,
            cancellationToken: cancellationToken);
        return ToHttpResponse(outcome);
    }
}
