using Justice.Contracts;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Bootstrap;

internal static class ErrorResponses
{
    public static async Task HandleExceptionAsync(HttpContext http)
    {
        var exception = http.Features.Get<IExceptionHandlerFeature>()?.Error;
        var error = exception switch
        {
            JusticeException businessError => businessError,
            Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException => new JusticeException(400, "CSRF_INVALID", "Запрос формы не подтверждён."),
            BadHttpRequestException => new JusticeException(400, "VALIDATION", "Проверьте формат запроса."),
            System.Text.Json.JsonException => new JusticeException(400, "VALIDATION", "Проверьте формат JSON."),
            DbUpdateConcurrencyException => new JusticeException(409, "stale_version", "Данные были изменены. Обновите страницу и повторите действие."),
            _ => new JusticeException(500, "server_error", "Не удалось выполнить операцию.")
        };
        http.Response.StatusCode = error.StatusCode;
        if (http.Request.Path.StartsWithSegments("/api"))
        {
            await http.Response.WriteAsJsonAsync(error.Error);
        }
        else
        {
            http.Response.ContentType = "text/plain; charset=utf-8";
            await http.Response.WriteAsync(error.Error.Message);
        }
    }

    public static async Task HandleStatusAsync(StatusCodeContext status)
    {
        var http = status.HttpContext;
        if (!http.Request.Path.StartsWithSegments("/api"))
        {
            return;
        }

        var error = http.Response.StatusCode switch
        {
            400 => new ApiError("bad_request", "Проверьте параметры запроса."),
            401 => new ApiError("session_inactive", "Сеанс завершён. Войдите снова."),
            403 => new ApiError("role_forbidden", "Недостаточно прав для действия."),
            404 => new ApiError("not_found", "Запись не найдена или недоступна."),
            _ => new ApiError("request_failed", "Не удалось выполнить запрос.")
        };
        await http.Response.WriteAsJsonAsync(error);
    }
}
