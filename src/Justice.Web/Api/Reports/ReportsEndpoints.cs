using Justice.Contracts;
using Justice.Web.Application.Common;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;
using static Justice.Web.Api.ApiRequest;

namespace Justice.Web.Api.Reports;

internal static class ReportsEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/tasks/{id}/reports", SubmitAsync);
        api.MapPost("/reports/{id}/review", ReviewAsync);
    }

    private static async Task<IResult> SubmitAsync(
        Guid id,
        V1ReportRequest input,
        HttpContext httpContext,
        MutationExecutor mutations,
        IWorkflow workflow,
        CancellationToken cancellationToken)
    {
        async Task<V1Report> ApplyChangeAsync()
        {
            var t = await workflow.SubmitAsync(
                CurrentUserId(httpContext),
                id,
                new(input.Text, input.Link, input.Version, IdempotencyKey(httpContext)),
                cancellationToken);
            return V1Mapping.Report(t.Reports.Last(), t);
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.reports.create",
            new
            {
                id,
                input = input
            },
            UserRole.Employee,
            "task",
            id,
            ApplyChangeAsync,
            201,
            cancellationToken);
        return ToHttpResponse(outcome);
    }

    private static async Task<IResult> ReviewAsync(
        Guid id,
        V1ReviewRequest input,
        HttpContext httpContext,
        MutationExecutor mutations,
        JusticeDb db,
        IWorkflow workflow,
        AuditQueries queries,
        CancellationToken cancellationToken)
    {
        async Task<V1TaskDetail> ApplyChangeAsync()
        {
            var taskId = await db.Set<WorkReport>().Where(x => x.Id == id).Select(x => x.TaskId).SingleAsync(cancellationToken);
            var decision = input.Decision switch
            {
                "ACCEPT" => ReviewDecision.Accept,
                "RETURN" => ReviewDecision.Return,
                _ => throw V1Mapping.Invalid("decision")
            };
            return V1Mapping.Detail(await workflow.ReviewAsync(
                    CurrentUserId(httpContext),
                    taskId,
                    new(id, decision, input.Comment, input.TaskVersion, IdempotencyKey(httpContext)),
                    cancellationToken), await queries.TaskAuditAsync(CurrentUserId(httpContext), taskId, cancellationToken));
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.reports.review",
            new
            {
                id,
                input = input
            },
            UserRole.Manager,
            "report",
            id,
            ApplyChangeAsync,
            cancellationToken: cancellationToken);
        return ToHttpResponse(outcome);
    }
}
