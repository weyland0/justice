using Justice.Contracts;
using Justice.Web.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Bootstrap;

internal static class AuthenticationRegistration
{
    public static IServiceCollection AddJusticeAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(WebSession.Scheme).AddCookie(WebSession.Scheme, options =>
            {
                options.LoginPath = "/Login";
                options.AccessDeniedPath = "/AccessDenied";
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = false;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Events.OnRedirectToLogin = c =>
                {
                    if (c.Request.Path.StartsWithSegments("/api"))
                    {
                        c.Response.StatusCode = 401;
                        return Task.CompletedTask;
                    }

                    c.Response.Redirect(c.RedirectUri);
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = c =>
                {
                    if (c.Request.Path.StartsWithSegments("/api"))
                    {
                        c.Response.StatusCode = 403;
                        return Task.CompletedTask;
                    }

                    c.Response.Redirect(c.RedirectUri);
                    return Task.CompletedTask;
                };
                options.Cookie.Name = "__Host-Justice";
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Events.OnValidatePrincipal = WebSession.ValidateAsync;
            }).AddScheme<AuthenticationSchemeOptions, ApiAuthenticationHandler>(ApiSessions.Scheme, _ =>
                {
                });
        services.AddAuthorization(options =>
            {
                options.AddPolicy("desktop", policy => policy.AddAuthenticationSchemes(ApiSessions.Scheme).RequireAuthenticatedUser().RequireRole(nameof(UserRole.Employee)));
                options.AddPolicy("v1", policy => policy.AddAuthenticationSchemes(ApiSessions.Scheme, WebSession.Scheme).RequireAuthenticatedUser());
            });
        return services;
    }
}
