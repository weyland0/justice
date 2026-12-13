using System.Security.Claims;
using Justice.Contracts;
using Justice.Web.Application.Accounts;
using Justice.Web.Data;
using Justice.Web.Infrastructure.Authentication;
using Justice.Web.Infrastructure.Time;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using static Justice.Web.Api.ApiRequest;

namespace Justice.Web.Api.Authentication;

internal static class AuthenticationEndpoints
{
    public static void MapAnonymous(RouteGroupBuilder anonymous)
    {
        anonymous.MapPost("/register", RegisterAsync);
        anonymous.MapPost("/login", LoginAsync);
    }

    public static void MapAuthenticated(RouteGroupBuilder api)
    {
        api.MapGet("/me", ProfileAsync);
        api.MapPost("/auth/password", ChangePasswordAsync);
    }

    public static void MapLogout(WebApplication app)
    {
        app.MapPost("/api/v1/auth/logout", LogoutAsync);
    }

    private static async Task<IResult> RegisterAsync(V1Register input, AccountsService accounts, CancellationToken cancellationToken)
    {
        await accounts.RegisterAsync(new(input.Login, input.Name, input.Password)
        {
            PasswordConfirmation = input.PasswordConfirmation
        }, cancellationToken);
        var user = await accounts.FindRegistrationAsync(input.Login, cancellationToken);
        return Results.Json(V1Mapping.User(user), statusCode: 201);
    }

    private static async Task<IResult> LoginAsync(
        V1Login input,
        HttpContext httpContext,
        AccountsService accounts,
        ApiSessions sessions,
        CompanyTime company,
        CancellationToken cancellationToken)
    {
        var user = await accounts.SignInAsync(new(input.Login, input.Password), cancellationToken);
        var client = input.Client ?? "WEB";
        if (client == "DESKTOP")
        {
            var session = await sessions.StartAsync(user, cancellationToken);
            return Results.Ok(new V1Session(
                    session.ExpiresAt,
                    user.RequirePasswordChange,
                    V1Mapping.User(user),
                    session.AccessToken,
                    company.Zone.Id));
        }

        if (client != "WEB")
        {
            throw V1Mapping.Invalid("client");
        }

        var webSession = await WebSession.SignInAsync(httpContext, user, cancellationToken);
        return Results.Ok(new V1Session(webSession.ExpiresAt, user.RequirePasswordChange, V1Mapping.User(user), null, company.Zone.Id));
    }

    private static async Task<V1Profile> ProfileAsync(
        HttpContext httpContext,
        JusticeDb db,
        AccountsService accounts,
        CompanyTime company,
        CancellationToken cancellationToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleAsync(x => x.Id == CurrentUserId(httpContext), cancellationToken);
        var sessionId = httpContext.User.FindFirstValue(WebSession.SessionClaim);
        var session = await db.Set<ApiSession>().SingleAsync(x => x.TokenHash == sessionId, cancellationToken);
        var user = V1Mapping.User(await accounts.DtoAsync(account, cancellationToken));
        return new V1Profile(
            user.Id,
            user.Version,
            user.Name,
            user.Login,
            user.Status,
            user.Roles,
            user.DepartmentId,
            user.ManagerId,
            user.AllowedDepartmentIds,
            session.ExpiresAt,
            account.RequirePasswordChange,
            company.Zone.Id);
    }

    private static async Task<IResult> ChangePasswordAsync(
        PasswordRequest input,
        HttpContext httpContext,
        AccountsService accounts,
        CancellationToken cancellationToken)
    {
        await accounts.ChangePasswordAsync(CurrentUserId(httpContext), input, cancellationToken);
        if (httpContext.User.Identity?.AuthenticationType == WebSession.Scheme)
        {
            await httpContext.SignOutAsync(WebSession.Scheme);
        }

        return Results.Ok(new
        {
            ok = true
        });
    }

    private static async Task<IResult> LogoutAsync(HttpContext httpContext, ApiSessions sessions, CancellationToken cancellationToken)
    {
        var token = ApiSessions.ReadToken(httpContext.Request);
        if (token != null)
        {
            await sessions.EndAsync(token, cancellationToken);
        }
        else
        {
            await httpContext.AuthenticateAsync(WebSession.Scheme).ContinueWith(_ => 0, cancellationToken);
            if (httpContext.User.Identity?.IsAuthenticated == true)
            {
                await httpContext.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(httpContext);
                await WebSession.SignOutAsync(httpContext, cancellationToken);
            }
        }

        return Results.Ok(new
        {
            ok = true
        });
    }
}
