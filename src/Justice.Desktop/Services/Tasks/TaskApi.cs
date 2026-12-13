using System.Net.Http;
using Justice.Contracts;

namespace Justice.Desktop.Services;

internal sealed class TaskApi(JusticeHttpClient transport)
{
    public async Task<IReadOnlyList<WorkTaskDto>> ListTasksAsync(CancellationToken cancellationToken)
    {
        var list = new List<WorkTaskDto>();
        int page = 1;
        while (true)
        {
            var pageResult = await transport.SendAsync<PageResult<V1Task>>(HttpMethod.Get, $"/api/v1/tasks?page={page}&pageSize=100", null, null, cancellationToken);
            list.AddRange(pageResult.Items.Select(ApiResponseMapping.Summary));
            if (page * 100 >= pageResult.Total)
            {
                break;
            }

            page++;
        }

        return list;
    }

    public async Task<WorkTaskDto> GetTaskAsync(Guid id, CancellationToken cancellationToken)
    {
        return ApiResponseMapping.Detail(await transport.SendAsync<V1TaskDetail>(HttpMethod.Get, $"/api/v1/tasks/{id}", null, null, cancellationToken));
    }

    public async Task<WorkTaskDto> ChangeTimerAsync(Guid id, TimerCommandRequest command, CancellationToken cancellationToken)
    {
        return ApiResponseMapping.Detail(await transport.SendAsync<V1TaskDetail>(
                HttpMethod.Post,
                $"/api/v1/tasks/{id}/" + (command.Action is TimerAction.Start or TimerAction.Resume ? "start" : "stop"),
                command.Action is TimerAction.Start or TimerAction.Resume ? new V1Version(command.Version) : (object)new V1Stop(command.Version, command.IntervalId ?? Guid.Empty, command.Action == TimerAction.Pause ? "PAUSE" : "FINISH"),
                command.RequestId,
                cancellationToken));
    }

    public async Task<WorkTaskDto> SubmitReportAsync(Guid id, SubmitReportRequest command, CancellationToken cancellationToken)
    {
        await transport.SendAsync<V1Report>(
            HttpMethod.Post,
            $"/api/v1/tasks/{id}/reports",
            new V1ReportRequest(command.Version, command.Text, command.Link),
            command.RequestId,
            cancellationToken);
        return await GetTaskAsync(id, cancellationToken);
    }
}
