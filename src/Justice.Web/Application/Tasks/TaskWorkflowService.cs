using Justice.Contracts;

namespace Justice.Web.Application.Tasks;

/// <summary>One entry point for task use cases shared by HTTP API and Razor Pages.</summary>
public sealed class TaskWorkflowService(
    TaskQueryService queries,
    TaskAssignmentService assignment,
    TaskTimerService timer,
    TaskReportService reports,
    TaskIntervalService intervals) : IWorkflow
{
    public Task<IReadOnlyList<WorkTaskDto>> ListAsync(Guid actor, WorkStatus? status = null, CancellationToken cancellationToken = default)
    {
        return queries.ListAsync(actor, status, cancellationToken);
    }

    public Task<WorkTaskDto> GetAsync(Guid actor, Guid taskId, CancellationToken cancellationToken = default)
    {
        return queries.GetAsync(actor, taskId, cancellationToken);
    }

    public Task<WorkTaskDto> AssignAsync(Guid actor, AssignTaskRequest input, CancellationToken cancellationToken = default)
    {
        return assignment.AssignAsync(actor, input, cancellationToken);
    }

    public Task<WorkTaskDto> TimerAsync(
        Guid actor,
        Guid taskId,
        TimerCommandRequest input,
        CancellationToken cancellationToken = default)
    {
        return timer.TimerAsync(actor, taskId, input, cancellationToken);
    }

    public Task<WorkTaskDto> SubmitAsync(
        Guid actor,
        Guid taskId,
        SubmitReportRequest input,
        CancellationToken cancellationToken = default)
    {
        return reports.SubmitAsync(actor, taskId, input, cancellationToken);
    }

    public Task<WorkTaskDto> ReviewAsync(
        Guid actor,
        Guid taskId,
        ReviewReportRequest input,
        CancellationToken cancellationToken = default)
    {
        return reports.ReviewAsync(actor, taskId, input, cancellationToken);
    }

    public Task<WorkTaskDto> CorrectAsync(
        Guid actor,
        Guid taskId,
        CorrectIntervalRequest input,
        CancellationToken cancellationToken = default)
    {
        return intervals.CorrectAsync(actor, taskId, input, cancellationToken);
    }
}
