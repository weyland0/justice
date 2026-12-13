namespace Justice.Contracts;

public interface IWorkflow
{
    Task<IReadOnlyList<WorkTaskDto>> ListAsync(Guid actor, WorkStatus? status = null, CancellationToken cancellationToken = default);
    Task<WorkTaskDto> GetAsync(Guid actor, Guid taskId, CancellationToken cancellationToken = default);
    Task<WorkTaskDto> AssignAsync(Guid actor, AssignTaskRequest input, CancellationToken cancellationToken = default);
    Task<WorkTaskDto> TimerAsync(
        Guid actor,
        Guid taskId,
        TimerCommandRequest input,
        CancellationToken cancellationToken = default);
    Task<WorkTaskDto> SubmitAsync(
        Guid actor,
        Guid taskId,
        SubmitReportRequest input,
        CancellationToken cancellationToken = default);
    Task<WorkTaskDto> ReviewAsync(
        Guid actor,
        Guid taskId,
        ReviewReportRequest input,
        CancellationToken cancellationToken = default);
    Task<WorkTaskDto> CorrectAsync(
        Guid actor,
        Guid taskId,
        CorrectIntervalRequest input,
        CancellationToken cancellationToken = default);
}
