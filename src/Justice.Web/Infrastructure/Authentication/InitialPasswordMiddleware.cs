using Justice.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Infrastructure.Authentication;

public sealed class InitialPasswordMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http)
    {
        if (http.User.Identity?.IsAuthenticated == true && http.User.HasClaim("password_change_required", "true"))
        {
            var path = http.Request.Path.Value ?? "";
            if (path is not ("/Password" or "/Logout" or "/api/v1/me" or "/api/v1/auth/password" or "/api/v1/auth/logout"))
            {
                if (path.StartsWith("/api/", StringComparison.Ordinal))
                {
                    http.Response.StatusCode = 403;
                    await http.Response.WriteAsJsonAsync(new ApiError("PASSWORD_CHANGE_REQUIRED", "Сначала смените временный пароль."));
                }
                else
                {
                    http.Response.Redirect("/Password");
                }

                return;
            }
        }

        await next(http);
    }
}
