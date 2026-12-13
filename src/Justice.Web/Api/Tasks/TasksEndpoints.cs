using Justice.Contracts;
using Justice.Web.Application.Common;
using Justice.Web.Application.Scales;
using Microsoft.EntityFrameworkCore;
using static Justice.Web.Api.ApiRequest;

namespace Justice.Web.Api.Tasks;

internal static class TasksEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/tasks", ListAsync);
        api.MapGet("/tasks/{id}", GetAsync);
        api.MapPost("/tasks", CreateAsync);
        api.MapPost("/tasks/{id}/start", StartAsync);
        api.MapPost("/tasks/{id}/stop", StopAsync);
    }

    private static Task<PageResult<V1Task>> ListAsync(HttpContext httpContext, TaskListQuery query, CancellationToken cancellationToken)
    {
        return query.ReadAsync(httpContext, cancellationToken);
    }

    private static async Task<V1TaskDetail> GetAsync(
        Guid id,
        HttpContext httpContext,
        IWorkflow workflow,
        AuditQueries queries,
        CancellationToken cancellationToken)
    {
        var actor = CurrentUserId(httpContext);
        var task = await workflow.GetAsync(actor, id, cancellationToken);
        var audit = await queries.TaskAuditAsync(actor, id, cancellationToken);
        return V1Mapping.Detail(task, audit);
    }

    private static async Task<IResult> CreateAsync(
        V1TaskCreate input,
        HttpContext httpContext,
        MutationExecutor mutations,
        ScaleService scales,
        IWorkflow workflow,
        CancellationToken cancellationToken)
    {
        async Task<V1Task> ApplyChangeAsync()
        {
            var optionId = await scales.SelectAttributesAsync(input.Attributes, cancellationToken);
            var request = new AssignTaskRequest(input.EmployeeId, input.Title, input.Description, input.ExpectedResult, optionId);
            var task = await workflow.AssignAsync(CurrentUserId(httpContext), request, cancellationToken);
            return V1Mapping.Task(task);
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.tasks.create",
            input,
            UserRole.Manager,
            "employee",
            input.EmployeeId,
            ApplyChangeAsync,
            201,
            cancellationToken);
        return ToHttpResponse(outcome);
    }

    private static async Task<IResult> StartAsync(
        Guid id,
        V1Version input,
        HttpContext httpContext,
        MutationExecutor mutations,
        IWorkflow workflow,
        AuditQueries queries,
        CancellationToken cancellationToken)
    {
        async Task<V1TaskDetail> ApplyChangeAsync()
        {
            var request = new TimerCommandRequest(TimerAction.Start, IdempotencyKey(httpContext))
            {
                Version = input.Version
            };
            var actor = CurrentUserId(httpContext);
            var task = await workflow.TimerAsync(actor, id, request, cancellationToken);
            var audit = await queries.TaskAuditAsync(actor, id, cancellationToken);
            return V1Mapping.Detail(task, audit);
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.tasks.start",
            new
            {
                id,
                input = input
            },
            UserRole.Employee,
            "task",
            id,
            ApplyChangeAsync,
            cancellationToken: cancellationToken);
        return ToHttpResponse(outcome);
    }

    private static async Task<IResult> StopAsync(
        Guid id,
        V1Stop input,
        HttpContext httpContext,
        MutationExecutor mutations,
        IWorkflow workflow,
        AuditQueries queries,
        CancellationToken cancellationToken)
    {
        async Task<V1TaskDetail> ApplyChangeAsync()
        {
            var action = input.Action switch
            {
                "PAUSE" => TimerAction.Pause,
                "FINISH" => TimerAction.Finish,
                _ => throw V1Mapping.Invalid("action")
            };
            var request = new TimerCommandRequest(action, IdempotencyKey(httpContext))
            {
                Version = input.Version,
                IntervalId = input.IntervalId
            };
            var actor = CurrentUserId(httpContext);
            var task = await workflow.TimerAsync(actor, id, request, cancellationToken);
            var audit = await queries.TaskAuditAsync(actor, id, cancellationToken);
            return V1Mapping.Detail(task, audit);
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.tasks.stop",
            new
            {
                id,
                input = input
            },
            UserRole.Employee,
            "task",
            id,
            ApplyChangeAsync,
            cancellationToken: cancellationToken);
        return ToHttpResponse(outcome);
    }
}
