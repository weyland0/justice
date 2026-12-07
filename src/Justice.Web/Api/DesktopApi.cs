using Justice.Contracts;
using Justice.Web.Services;

namespace Justice.Web.Api;

internal static class DesktopApi
{
    public static void MapDesktopApi(this WebApplication app)
    {
        app.MapPost(ApiRoutes.Register, async (RegistrationRequest input, IAccounts accounts, CancellationToken ct) =>
        {
            await accounts.RegisterAsync(input, ct);
            return Results.NoContent();
        });
        app.MapPost(ApiRoutes.Login, async (LoginRequest input, IAccounts accounts, ApiSessions sessions, CancellationToken ct) =>
        {
            var user = await accounts.SignInAsync(input, ct);
            return Results.Ok(await sessions.StartAsync(user, ct));
        });

        var api = app.MapGroup("/api").RequireAuthorization("desktop");
        api.MapPost("/auth/logout", async (HttpContext http, ApiSessions sessions, CancellationToken ct) =>
        {
            await sessions.EndAsync(ApiSessions.ReadToken(http.Request)!, ct);
            return Results.NoContent();
        });
        api.MapGet("/auth/me", async (HttpContext http, IAccess access, CancellationToken ct) =>
            AccountsService.ToDto(await access.RequireAsync(WebSession.Actor(http.User), ct, UserRole.Employee)));
        api.MapGet("/tasks", async (HttpContext http, IWorkflow workflow, WorkStatus? status, CancellationToken ct) =>
            await workflow.ListAsync(WebSession.Actor(http.User), status, ct));
        api.MapGet("/tasks/{id:guid}", async (Guid id, HttpContext http, IWorkflow workflow, CancellationToken ct) =>
            await workflow.GetAsync(WebSession.Actor(http.User), id, ct));
        api.MapPost("/tasks/{id:guid}/timer", async (Guid id, TimerCommandRequest input,
            HttpContext http, IWorkflow workflow, CancellationToken ct) =>
            await workflow.TimerAsync(WebSession.Actor(http.User), id, input, ct));
        api.MapPost("/tasks/{id:guid}/reports", async (Guid id, SubmitReportRequest input,
            HttpContext http, IWorkflow workflow, CancellationToken ct) =>
            await workflow.SubmitAsync(WebSession.Actor(http.User), id, input, ct));
        api.MapGet("/statistics", async (DateOnly from, DateOnly to, HttpContext http, IManagement management, CancellationToken ct) =>
            await management.StatisticsAsync(WebSession.Actor(http.User), new PeriodQuery(from, to), ct));
        api.MapGet("/payments", async (DateOnly from, DateOnly to, HttpContext http, IManagement management, CancellationToken ct) =>
            await management.ListPaymentsAsync(WebSession.Actor(http.User), new PeriodQuery(from, to), ct));
    }
}
