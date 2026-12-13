using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Justice.Contracts;

namespace Justice.Desktop.Services;

internal sealed class JusticeHttpClient(HttpClient http, SessionTokenStore tokens)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };
    public async Task<T> SendAsync<T>(
        HttpMethod method,
        string path,
        object? input,
        Guid? key,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (input != null)
        {
            request.Content = JsonContent.Create(input, options: Json);
        }

        if (tokens.Read() is { } token)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (key != null)
        {
            request.Headers.Add("Idempotency-Key", key.ToString());
        }

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            ApiError? error = null;
            try
            {
                error = await response.Content.ReadFromJsonAsync<ApiError>(Json, cancellationToken);
            }
            catch (JsonException)
            {
            }

            throw new JusticeException(
                (int)response.StatusCode,
                error?.Code ?? "HTTP_ERROR",
                error?.Message ?? "Не удалось выполнить запрос.",
                error?.Field,
                error?.CurrentVersion);
        }

        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken) ?? throw new JsonException("Пустой ответ сервера.");
    }
}
