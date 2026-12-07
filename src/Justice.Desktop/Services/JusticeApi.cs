using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Justice.Contracts;

namespace Justice.Desktop.Services;

public interface IJusticeApi
{
    Task RegisterAsync(RegistrationRequest request, CancellationToken cancellationToken);
    Task<UserDto> SignInAsync(LoginRequest request, CancellationToken cancellationToken);
    Task SignOutAsync(CancellationToken cancellationToken);
    void ClearSession();
    Task<IReadOnlyList<WorkTaskDto>> ListTasksAsync(CancellationToken cancellationToken);
    Task<WorkTaskDto> GetTaskAsync(Guid id, CancellationToken cancellationToken);
    Task<WorkTaskDto> ChangeTimerAsync(Guid id, TimerCommandRequest request, CancellationToken cancellationToken);
    Task<WorkTaskDto> SubmitReportAsync(Guid id, SubmitReportRequest request, CancellationToken cancellationToken);
    Task<StatisticsDto> GetStatisticsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

public sealed class JusticeApi(HttpClient httpClient) : IJusticeApi
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private string? accessToken;

    public async Task RegisterAsync(RegistrationRequest request, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, ApiRoutes.Register, request, false, cancellationToken);
    }

    public async Task<UserDto> SignInAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var session = await ReadAsync<SessionDto>(HttpMethod.Post, ApiRoutes.Login, request, false, cancellationToken);
        accessToken = session.AccessToken;
        return session.User;
    }

    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, ApiRoutes.Logout, null, true, cancellationToken);
        ClearSession();
    }

    public void ClearSession() => accessToken = null;

    public async Task<IReadOnlyList<WorkTaskDto>> ListTasksAsync(CancellationToken cancellationToken) =>
        await ReadAsync<WorkTaskDto[]>(HttpMethod.Get, ApiRoutes.Tasks, null, true, cancellationToken);

    public Task<WorkTaskDto> GetTaskAsync(Guid id, CancellationToken cancellationToken) =>
        ReadAsync<WorkTaskDto>(HttpMethod.Get, ApiRoutes.Task(id), null, true, cancellationToken);

    public Task<WorkTaskDto> ChangeTimerAsync(Guid id, TimerCommandRequest request, CancellationToken cancellationToken) =>
        ReadAsync<WorkTaskDto>(HttpMethod.Post, ApiRoutes.Timer(id), request, true, cancellationToken);

    public Task<WorkTaskDto> SubmitReportAsync(Guid id, SubmitReportRequest request, CancellationToken cancellationToken) =>
        ReadAsync<WorkTaskDto>(HttpMethod.Post, ApiRoutes.Report(id), request, true, cancellationToken);

    public Task<StatisticsDto> GetStatisticsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        ReadAsync<StatisticsDto>(HttpMethod.Get, PeriodPath(ApiRoutes.Statistics, from, to), null, true, cancellationToken);

    public async Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await ReadAsync<PaymentDto[]>(HttpMethod.Get, PeriodPath(ApiRoutes.Payments, from, to), null, true, cancellationToken);

    private static string PeriodPath(string route, DateOnly from, DateOnly to) =>
        string.Create(CultureInfo.InvariantCulture, $"{route}?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");

    private async Task<T> ReadAsync<T>(HttpMethod method, string path, object? body,
        bool authenticated, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, path, body, authenticated, cancellationToken);
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken)
            ?? throw new JsonException("В ответе сервера отсутствуют данные.");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body,
        bool authenticated, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: JsonOptions);
        }

        if (authenticated && accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            ApiError? error = null;
            try
            {
                error = await response.Content.ReadFromJsonAsync<ApiError>(JsonOptions, cancellationToken);
            }
            catch (Exception exception) when (exception is JsonException or NotSupportedException)
            {
                // Some errors, such as a proxy outage, have no API response body.
            }

            throw new JusticeException((int)response.StatusCode, error?.Code ?? "http_error",
                string.IsNullOrWhiteSpace(error?.Message) ? StatusMessage(response.StatusCode) : error.Message,
                error?.Field);
        }
    }

    private static string StatusMessage(HttpStatusCode status) => status switch
    {
        HttpStatusCode.BadRequest => "Проверьте введённые данные.",
        HttpStatusCode.Unauthorized => "Вход отклонён или сеанс закончился.",
        HttpStatusCode.Forbidden => "У вас нет доступа к этому действию.",
        HttpStatusCode.NotFound => "Запись не найдена.",
        HttpStatusCode.Conflict => "Состояние изменилось. Обновите данные.",
        _ => $"Сервер отклонил запрос (код {(int)status})."
    };
}
