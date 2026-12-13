using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Justice.Contracts;
namespace Justice.Desktop.Services;

public interface IJusticeApi
{
    Task RegisterAsync(RegistrationRequest request, CancellationToken ct);
    Task<UserDto> SignInAsync(LoginRequest request, CancellationToken ct);
    Task SignOutAsync(CancellationToken ct);
    void ClearSession();
    Task<IReadOnlyList<WorkTaskDto>> ListTasksAsync(CancellationToken ct);
    Task<WorkTaskDto> GetTaskAsync(Guid id, CancellationToken ct);
    Task<WorkTaskDto> ChangeTimerAsync(Guid id, TimerCommandRequest request, CancellationToken ct);
    Task<WorkTaskDto> SubmitReportAsync(Guid id, SubmitReportRequest request, CancellationToken ct);
    Task<StatisticsDto> GetStatisticsAsync(DateOnly from, DateOnly to, CancellationToken ct);
    Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(DateOnly from, DateOnly to, CancellationToken ct);
    Task ChangePasswordAsync(PasswordRequest request, CancellationToken ct);
}
public sealed class JusticeApi(HttpClient http) : IJusticeApi
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };
    private byte[]? protectedToken;
    public void ClearSession()
    {
        if (protectedToken != null)
            CryptographicOperations.ZeroMemory(protectedToken);
        protectedToken = null;
    }
    private string? Token => protectedToken == null ? null : Encoding.UTF8.GetString(ProtectedData.Unprotect(protectedToken, null, DataProtectionScope.CurrentUser));
    public async Task RegisterAsync(RegistrationRequest r, CancellationToken ct) => await Send<object>(HttpMethod.Post, "/api/v1/auth/register", new V1Register(r.DisplayName, r.Login, r.Password, r.PasswordConfirmation ?? ""), null, ct);
    public async Task<UserDto> SignInAsync(LoginRequest r, CancellationToken ct)
    {
        var s = await Send<V1Session>(HttpMethod.Post, "/api/v1/auth/login", new V1Login(r.Login, r.Password, "DESKTOP"), null, ct);
        ClearSession();
        protectedToken = ProtectedData.Protect(Encoding.UTF8.GetBytes(s.DesktopToken ?? throw new JsonException("Нет токена сеанса.")), null, DataProtectionScope.CurrentUser);
        Justice.Desktop.ViewModels.Display.Timezone = s.Timezone;
        return new(s.User.Id, s.User.Login, s.User.Name, UserRole.Employee, AccountStatus.Active, s.User.DepartmentId, s.User.ManagerId)
        {
            Version = s.User.Version,
            Roles = s.User.Roles.Select(Role).ToArray(),
            RequirePasswordChange = s.RequirePasswordChange,
            AllowedDepartmentIds = s.User.AllowedDepartmentIds
        };
    }
    public async Task SignOutAsync(CancellationToken ct)
    {
        try
        {
            await Send<object>(HttpMethod.Post, "/api/v1/auth/logout", new
            {
            }, null, ct);
        }
        finally { ClearSession(); }
    }
    public async Task ChangePasswordAsync(PasswordRequest r, CancellationToken ct)
    {
        await Send<object>(HttpMethod.Post, "/api/v1/auth/password", r, null, ct);
        ClearSession();
    }
    public async Task<IReadOnlyList<WorkTaskDto>> ListTasksAsync(CancellationToken ct)
    {
        var list = new List<WorkTaskDto>();
        int page = 1;
        while (true)
        {
            var p = await Send<PageResult<V1Task>>(HttpMethod.Get, $"/api/v1/tasks?page={page}&pageSize=100", null, null, ct);
            list.AddRange(p.Items.Select(Summary));
            if (page * 100 >= p.Total)
                break;
            page++;
        }
        return list;
    }
    public async Task<WorkTaskDto> GetTaskAsync(Guid id, CancellationToken ct) => Detail(await Send<V1TaskDetail>(HttpMethod.Get, $"/api/v1/tasks/{id}", null, null, ct));
    public async Task<WorkTaskDto> ChangeTimerAsync(Guid id, TimerCommandRequest r, CancellationToken ct) => Detail(await Send<V1TaskDetail>(HttpMethod.Post, $"/api/v1/tasks/{id}/" + (r.Action is TimerAction.Start or TimerAction.Resume ? "start" : "stop"),
        r.Action is TimerAction.Start or TimerAction.Resume ? new V1Version(r.Version) : (object)new V1Stop(r.Version, r.IntervalId ?? Guid.Empty, r.Action == TimerAction.Pause ? "PAUSE" : "FINISH"), r.RequestId, ct));
    public async Task<WorkTaskDto> SubmitReportAsync(Guid id, SubmitReportRequest r, CancellationToken ct)
    {
        await Send<V1Report>(HttpMethod.Post, $"/api/v1/tasks/{id}/reports", new V1ReportRequest(r.Version, r.Text, r.Link), r.RequestId, ct);
        return await GetTaskAsync(id, ct);
    }
    public async Task<StatisticsDto> GetStatisticsAsync(DateOnly from, DateOnly to, CancellationToken ct) => Statistics(await Send<V1Statistics>(HttpMethod.Get, $"/api/v1/statistics?startDate={from:yyyy-MM-dd}&endDate={to:yyyy-MM-dd}", null, null, ct));
    public async Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var result = new List<PaymentDto>();
        int page = 1;
        while (true)
        {
            var p = await Send<PageResult<V1Payment>>(HttpMethod.Get, $"/api/v1/payments?startDate={from:yyyy-MM-dd}&endDate={to:yyyy-MM-dd}&page={page}&pageSize=100", null, null, ct);
            foreach (var x in p.Items)
            {
                var history = new List<PaymentRevisionDto>();
                foreach (var r in x.Revisions)
                {
                    var v = r.Version == x.Version ? x : await Send<V1Payment>(HttpMethod.Get, $"/api/v1/payments/{x.Id}?revision={r.Version}", null, null, ct);
                    history.Add(new(v.Version, v.Salary, v.Bonus, v.Reason, v.CreatedAt, v.AuthorId.ToString(), Statistics(v.StatisticsSnapshot)));
                }
                result.Add(new(x.Id, x.EmployeeId, "", x.StartDate, x.EndDate, history.Single(r => r.Version == x.Version), history));
            }
            if (page * 100 >= p.Total)
                break;
            page++;
        }
        return result;
    }
    private async Task<T> Send<T>(HttpMethod method, string path, object? input, Guid? key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (input != null)
            request.Content = JsonContent.Create(input, options: Json);
        if (Token is { } token)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (key != null)
            request.Headers.Add("Idempotency-Key", key.ToString());
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            ApiError? error = null;
            try
            {
                error = await response.Content.ReadFromJsonAsync<ApiError>(Json, ct);
            }
            catch (JsonException) { }
            throw new JusticeException((int)response.StatusCode, error?.Code ?? "HTTP_ERROR", error?.Message ?? "Не удалось выполнить запрос.", error?.Field, error?.CurrentVersion);
        }
        return await response.Content.ReadFromJsonAsync<T>(Json, ct) ?? throw new JsonException("Пустой ответ сервера.");
    }
    private static WorkStatus Status(string x) => x switch { "ASSIGNED" => WorkStatus.Assigned, "WORKING" => WorkStatus.InProgress, "REVIEW" => WorkStatus.InReview, "REWORK" => WorkStatus.ChangesRequested, "ACCEPTED" => WorkStatus.Accepted, _ => throw new JsonException("Неизвестный статус") };
    private static UserRole Role(string x) => x switch { "EXECUTOR" => UserRole.Employee, "MANAGER" => UserRole.Manager, "ADMIN" => UserRole.Administrator, "HEAD" => UserRole.Director, _ => throw new JsonException("Неизвестная роль") };
    private static WorkTaskDto Summary(V1Task t) => new(t.Id, t.EmployeeId, "", t.Title, t.Description, t.ExpectedResult, t.ScaleId, t.Coefficient, Status(t.Status), t.Version, new(t.ActiveIntervalId != null ? TimerState.Running : Status(t.Status) == WorkStatus.Assigned ? TimerState.Idle : TimerState.Paused, DateTimeOffset.UtcNow, null, 0), t.AcceptedAt, null, null, [], []) { CreatedAt = t.CreatedAt, Attributes = t.Attributes };
    private static WorkTaskDto Detail(V1TaskDetail d)
    {
        var t = d.Task;
        var intervals = d.Intervals.Select(x => new IntervalDto(x.Id, x.StartUtc, x.EndUtc, x.Version)).ToArray();
        var closed = intervals.Sum(x => x.End is { } e ? (e - x.Start).Ticks : 0L);
        var report = d.Reports.Select(r => { var review = d.Reviews.SingleOrDefault(x => x.ReportId == r.Id); return new ReportDto(r.Id, r.Number, r.Text, r.Link, r.SentAt, review == null ? null : review.Decision == "ACCEPT" ? ReviewDecision.Accept : ReviewDecision.Return, review?.Comment, review?.ManagerId.ToString(), review?.ReviewedAt) { TaskId = t.Id, SenderId = r.SenderId, ReviewerId = review?.ManagerId, IntervalsSnapshot = r.IntervalsSnapshot.Select(x => new IntervalDto(x.Id, x.StartUtc, x.EndUtc, x.Version)).ToArray(), ReviewedIntervals = review?.ReviewedIntervals.Select(x => new IntervalDto(x.Id, x.StartUtc, x.EndUtc, x.Version)).ToArray() ?? [] }; }).ToArray();
        var active = intervals.SingleOrDefault(x => x.End == null);
        var state = active != null ? TimerState.Running : Status(t.Status) == WorkStatus.Assigned ? TimerState.Idle : TimerState.Paused;
        return Summary(t) with
        {
            Timer = new(state, d.ServerNow, active?.Start, closed / TimeSpan.TicksPerSecond),
            Intervals = intervals,
            Reports = report,
            ActualHours = t.AcceptedAt != null ? closed / (decimal)TimeSpan.TicksPerHour : null,
            WeightedHours = t.AcceptedAt != null ? closed / (decimal)TimeSpan.TicksPerHour * t.Coefficient : null,
            ActualMilliseconds = closed / TimeSpan.TicksPerMillisecond,
            WeightedMilliseconds = closed / (decimal)TimeSpan.TicksPerMillisecond * t.Coefficient
        };
    }
    private static StatisticsDto Statistics(V1Statistics s) => new(s.StartDate, s.EndDate, s.TaskCount, s.ActualHours, s.WeightedHours, s.Tasks.Select(t => new StatisticsRow(t.TaskId, t.EmployeeId, "", t.TaskId.ToString(), t.AcceptedAt, t.ActualMilliseconds / 3600000m, t.WeightedMilliseconds / 3600000m, null) { ActualMilliseconds = t.ActualMilliseconds, WeightedMilliseconds = t.WeightedMilliseconds, Coefficient = t.Coefficient }).ToArray()) { Timezone = s.Timezone, Revision = s.Revision, ActualMilliseconds = s.ActualMilliseconds, WeightedMilliseconds = s.WeightedMilliseconds };
}
