using System.Security.Claims;
using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Data;
using Justice.Web.Services;
using Justice.Web.Workflow;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
namespace Justice.Web.Api;

internal static class V1Api
{
    private static Guid Actor(HttpContext h) => WebSession.Actor(h.User);
    private static Guid Key(HttpContext h) => Guid.TryParse(h.Request.Headers["Idempotency-Key"], out var id) && id != Guid.Empty ? id : throw new JusticeException(400, "IDEMPOTENCY_KEY_REQUIRED", "Укажите UUID в Idempotency-Key.");
    private static IResult Result(MutationOutcome x) => Results.Json(x.Body, statusCode: x.StatusCode);
    private static (int Page, int Size) Paging(HttpRequest r)
    {
        int Number(string key, int fallback) => !r.Query.ContainsKey(key) ? fallback : int.TryParse(r.Query[key], out var n) ? n : throw V1Mapping.Invalid(key);
        var page = Number("page", 1);
        var size = Number("pageSize", 50);
        if (page < 1 || size < 1 || size > 100)
            throw V1Mapping.Invalid("page");
        return (page, size);
    }
    private static PageResult<T> Page<T>(HttpRequest r, IReadOnlyList<T> items)
    {
        var (p, s) = Paging(r);
        return new((long)(p - 1) * s >= items.Count ? [] : items.Skip((p - 1) * s).Take(s).ToArray(), p, s, items.Count);
    }
    public static void MapV1Api(this WebApplication app)
    {
        var anonymous = app.MapGroup("/api/v1/auth");
        anonymous.AddEndpointFilter(async (context, next) => { RequestValidation.Check(context); return await next(context); });
        anonymous.MapPost("/register", async (V1Register i, AccountsService a, CancellationToken ct) =>
        {
            await a.RegisterAsync(new(i.Login, i.Name, i.Password)
            {
                PasswordConfirmation = i.PasswordConfirmation
            }, ct);
            var user = await a.FindRegistrationAsync(i.Login, ct);
            return Results.Json(V1Mapping.User(user), statusCode: 201);
        });
        anonymous.MapPost("/login", async (V1Login i, HttpContext h, AccountsService a, ApiSessions sessions, CompanyTime company, CancellationToken ct) =>
        {
            var user = await a.SignInAsync(new(i.Login, i.Password), ct);
            var client = i.Client ?? "WEB";
            if (client == "DESKTOP")
            {
                var s = await sessions.StartAsync(user, ct);
                return Results.Ok(new V1Session(s.ExpiresAt, user.RequirePasswordChange, V1Mapping.User(user), s.AccessToken, company.Zone.Id));
            }
            if (client != "WEB")
                throw V1Mapping.Invalid("client");
            var webSession = await WebSession.SignInAsync(h, user, ct);
            return Results.Ok(new V1Session(webSession.ExpiresAt, user.RequirePasswordChange, V1Mapping.User(user), null, company.Zone.Id));
        });
        var api = app.MapGroup("/api/v1").RequireAuthorization("v1");
        api.AddEndpointFilter(async (context, next) =>
        {
            RequestValidation.Check(context);
            var h = context.HttpContext;
            if (h.User.Identity?.AuthenticationType == WebSession.Scheme && !HttpMethods.IsGet(h.Request.Method))
                await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h);
            return await next(context);
        });
        api.MapGet("/me", async (HttpContext h, JusticeDb db, AccountsService a, CompanyTime company, CancellationToken ct) =>
        {
            var u = await db.Accounts.AsNoTracking().SingleAsync(x => x.Id == Actor(h), ct);
            var sessionId = h.User.FindFirstValue(WebSession.SessionClaim);
            var s = await db.Set<ApiSession>().SingleAsync(x => x.TokenHash == sessionId, ct);
            var user = V1Mapping.User(await a.DtoAsync(u, ct));
            return new
            {
                user.Id,
                user.Version,
                user.Name,
                user.Login,
                user.Status,
                user.Roles,
                user.DepartmentId,
                user.ManagerId,
                user.AllowedDepartmentIds,
                s.ExpiresAt,
                u.RequirePasswordChange,
                timezone = company.Zone.Id
            };
        });
        api.MapPost("/auth/password", async (PasswordRequest i, HttpContext h, AccountsService a, CancellationToken ct) => { await a.ChangePasswordAsync(Actor(h), i, ct); if (h.User.Identity?.AuthenticationType == WebSession.Scheme) await h.SignOutAsync(WebSession.Scheme); return Results.Ok(new { ok = true }); });
        // Logout is also mapped anonymously below to make an expired/repeated logout safe.
        api.MapGet("/tasks", async (HttpContext h, JusticeDb db, IAccess access, IWorkflow wf, CompanyTime company, CancellationToken ct) =>
        {
            var actor = Actor(h);
            var u = await access.RequireAsync(actor, ct, UserRole.Employee, UserRole.Manager);
            var q = db.Set<WorkTask>().AsNoTracking().Where(t => (u.RolesMask & 1) != 0 && t.EmployeeId == actor || (u.RolesMask & 2) != 0 && t.Employee.ManagerId == actor);
            if (h.Request.Query["status"].FirstOrDefault() is { } status)
            {
                var s = V1Mapping.Status(status);
                q = q.Where(t => t.Status == s);
            }
            if (Date(h, "fromDate") is { } from)
                q = q.Where(t => t.CreatedAt >= company.StartOfDay(from));
            if (Date(h, "toDate") is { } to)
                q = q.Where(t => t.CreatedAt < company.StartOfDay(to));
            var (p, siz) = Paging(h.Request);
            var total = await q.CountAsync(ct);
            if ((long)(p - 1) * siz >= total)
                return new PageResult<V1Task>([], p, siz, total);
            var records = await q.OrderByDescending(t => t.CreatedAt).ThenBy(t => t.Id).Skip((p - 1) * siz).Take(siz).ToArrayAsync(ct);
            var ids = records.Select(x => x.Id).ToArray();
            var active = await db.Set<WorkInterval>().AsNoTracking().Where(i => ids.Contains(i.TaskId) && i.End == null).ToDictionaryAsync(i => i.TaskId, i => i.Id, ct);
            var rows = records.Select(t => new V1Task(t.Id, t.Version, t.Title, t.Description, t.ExpectedResult, t.EmployeeId, JsonSerializer.Deserialize<Dictionary<string, string>>(t.AttributesJson) ?? [], t.CreatedAt, V1Mapping.Status(t.Status), t.ScaleVersionId, t.Coefficient, t.AcceptedAt, active.TryGetValue(t.Id, out var interval) ? interval : null)).ToArray();
            return new PageResult<V1Task>(rows, p, siz, total);
        });
        api.MapGet("/tasks/{id}", async (Guid id, HttpContext h, IWorkflow wf, V1Queries queries, CancellationToken ct) => V1Mapping.Detail(await wf.GetAsync(Actor(h), id, ct), await queries.TaskAuditAsync(Actor(h), id, ct)));
        api.MapPost("/tasks", async (V1TaskCreate i, HttpContext h, Mutations m, ManagementService mg, IWorkflow wf, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.tasks.create", i, UserRole.Manager, "employee", i.EmployeeId, async () => V1Mapping.Task(await wf.AssignAsync(Actor(h), new(i.EmployeeId, i.Title, i.Description, i.ExpectedResult, await mg.SelectAttributesAsync(i.Attributes, ct)), ct)), 201, ct)));
        api.MapPost("/tasks/{id}/start", async (Guid id, V1Version i, HttpContext h, Mutations m, IWorkflow wf, V1Queries queries, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.tasks.start", new { id, input = i }, UserRole.Employee, "task", id, async () => V1Mapping.Detail(await wf.TimerAsync(Actor(h), id, new(TimerAction.Start, Key(h)) { Version = i.Version }, ct), await queries.TaskAuditAsync(Actor(h), id, ct)), ct: ct)));
        api.MapPost("/tasks/{id}/stop", async (Guid id, V1Stop i, HttpContext h, Mutations m, IWorkflow wf, V1Queries queries, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.tasks.stop", new
        {
            id,
            input = i
        }, UserRole.Employee, "task", id, async () =>
        {
            var action = i.Action switch
            {
                "PAUSE" => TimerAction.Pause,
                "FINISH" => TimerAction.Finish,
                _ => throw V1Mapping.Invalid("action")
            };
            return V1Mapping.Detail(await wf.TimerAsync(Actor(h), id, new(action, Key(h))
            {
                Version = i.Version,
                IntervalId = i.IntervalId
            }, ct), await queries.TaskAuditAsync(Actor(h), id, ct));
        }, ct: ct)));
        api.MapPost("/tasks/{id}/reports", async (Guid id, V1ReportRequest i, HttpContext h, Mutations m, IWorkflow wf, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.reports.create", new { id, input = i }, UserRole.Employee, "task", id, async () => { var t = await wf.SubmitAsync(Actor(h), id, new(i.Text, i.Link, i.Version, Key(h)), ct); return V1Mapping.Report(t.Reports.Last(), t); }, 201, ct)));
        api.MapPost("/reports/{id}/review", async (Guid id, V1ReviewRequest i, HttpContext h, Mutations m, JusticeDb db, IWorkflow wf, V1Queries queries, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.reports.review", new
        {
            id,
            input = i
        }, UserRole.Manager, "report", id, async () =>
        {
            var taskId = await db.Set<WorkReport>().Where(x => x.Id == id).Select(x => x.TaskId).SingleAsync(ct);
            var decision = i.Decision switch
            {
                "ACCEPT" => ReviewDecision.Accept,
                "RETURN" => ReviewDecision.Return,
                _ => throw V1Mapping.Invalid("decision")
            };
            return V1Mapping.Detail(await wf.ReviewAsync(Actor(h), taskId, new(id, decision, i.Comment, i.TaskVersion, Key(h)), ct), await queries.TaskAuditAsync(Actor(h), taskId, ct));
        }, ct: ct)));
        api.MapPut("/intervals/{id}", async (Guid id, V1IntervalEdit i, HttpContext h, Mutations m, JusticeDb db, IWorkflow wf, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.intervals.edit", new { id, input = i }, UserRole.Manager, "interval", id, async () => { var tid = await db.Set<WorkInterval>().Where(x => x.Id == id).Select(x => x.TaskId).SingleAsync(ct); var t = await wf.CorrectAsync(Actor(h), tid, new(id, i.StartUtc, i.EndUtc, i.Reason, i.Version) { RequestId = Key(h) }, ct); return V1Mapping.Interval(t.Intervals.Single(x => x.Id == id), t); }, ct: ct)));
        api.MapPost("/intervals/{id}/close", async (Guid id, V1IntervalClose i, HttpContext h, Mutations m, JusticeDb db, IWorkflow wf, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.intervals.close", new { id, input = i }, UserRole.Manager, "interval", id, async () => { var interval = await db.Set<WorkInterval>().AsNoTracking().SingleAsync(x => x.Id == id, ct); var t = await wf.CorrectAsync(Actor(h), interval.TaskId, new(id, interval.Start, i.EndUtc, i.Reason, i.Version) { RequestId = Key(h), CloseOpen = true }, ct); return V1Mapping.Interval(t.Intervals.Single(x => x.Id == id), t); }, ct: ct)));
        api.MapGet("/statistics", async (HttpContext h, V1Queries q, CancellationToken ct) => V1Mapping.Statistics(await q.StatisticsAsync(Actor(h), RequiredDate(h, "startDate"), RequiredDate(h, "endDate"), GuidValue(h, "departmentId"), Ids(h, "employeeIds"), ct)));
        api.MapGet("/payments", async (HttpContext h, V1Queries q, CancellationToken ct) => Page(h.Request, await q.PaymentsAsync(Actor(h), GuidValue(h, "employeeId"), Date(h, "startDate"), Date(h, "endDate"), ct)));
        api.MapGet("/payments/{id}", async (Guid id, HttpContext h, V1Queries q, CancellationToken ct) => await q.PaymentAsync(Actor(h), id, h.Request.Query.ContainsKey("revision") ? long.TryParse(h.Request.Query["revision"], out var v) ? v : throw V1Mapping.Invalid("revision") : null, ct));
        api.MapPost("/payments", async (V1PaymentCreate i, HttpContext h, Mutations m, ManagementService mg, V1Queries q, JusticeDb db, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.payments.create", i, UserRole.Manager, "employee", i.EmployeeId, async () =>
        {
            if (await db.Set<Payment>().AnyAsync(p => p.EmployeeId == i.EmployeeId && p.From == i.StartDate && p.To == i.EndDate, ct))
                throw new JusticeException(409, "PAYMENT_EXISTS", "Решение уже существует.");
            var p = await mg.SavePaymentAsync(Actor(h), new(i.EmployeeId, i.StartDate, i.EndDate, i.Salary, i.Bonus, i.Reason, null, Key(h))
            {
                StatisticsRevision = i.StatisticsRevision
            }, ct);
            return await q.PaymentAsync(Actor(h), p.Id, null, ct);
        }, 201, ct)));
        api.MapPut("/payments/{id}", async (Guid id, V1PaymentEdit i, HttpContext h, Mutations m, ManagementService mg, V1Queries q, JusticeDb db, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.payments.edit", new { id, input = i }, UserRole.Manager, "payment", id, async () => { var p = await db.Set<Payment>().AsNoTracking().SingleAsync(x => x.Id == id, ct); await mg.SavePaymentAsync(Actor(h), new(p.EmployeeId, p.From, p.To, i.Salary, i.Bonus, i.Reason, i.Version, Key(h)) { StatisticsRevision = i.StatisticsRevision }, ct); return await q.PaymentAsync(Actor(h), id, null, ct); }, ct: ct)));
        api.MapGet("/users", async (HttpContext h, IAccounts a, CancellationToken ct) => { var users = await a.ListAccountsAsync(Actor(h), ct); if (h.Request.Query["status"].FirstOrDefault() is { } s) users = users.Where(u => u.Status == V1Mapping.Access(s)).ToArray(); return Page(h.Request, users.Select(V1Mapping.User).ToArray()); });
        api.MapPost("/users", async (V1UserCreate i, HttpContext h, Mutations m, AccountsService a, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.users.create", i, UserRole.Administrator, null, null, async () => V1Mapping.User(await a.CreateAsync(Actor(h), new(i.Name, i.Login, i.InitialPassword, i.Roles.Select(V1Mapping.Role).ToArray(), i.DepartmentId, i.ManagerId, i.AllowedDepartmentIds), ct)), 201, ct)));
        api.MapPut("/users/{id}/access", async (Guid id, V1AccessEdit i, HttpContext h, Mutations m, AccountsService a, JusticeDb db, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.users.access", new { id, input = i }, UserRole.Administrator, "user", id, async () => { var roles = i.Roles.Select(V1Mapping.Role).ToArray(); await a.UpdateAsync(Actor(h), id, new(V1Mapping.Access(i.Status), roles.FirstOrDefault(), i.DepartmentId, i.ManagerId) { Version = i.Version, Reason = i.Reason, Roles = roles, AllowedDepartmentIds = i.AllowedDepartmentIds }, ct); return V1Mapping.User(await a.DtoAsync(await db.Accounts.AsNoTracking().SingleAsync(x => x.Id == id, ct), ct)); }, ct: ct)));
        api.MapGet("/departments", async (HttpContext h, IAccounts a, CancellationToken ct) => Page(h.Request, await a.ListDepartmentsAsync(Actor(h), ct)));
        api.MapGet("/scales", async (HttpContext h, IManagement mg, CancellationToken ct) => Page(h.Request, (await mg.ListScalesAsync(Actor(h), ct)).Select(V1Mapping.Scale).ToArray()));
        api.MapPost("/scales", async (V1ScaleInput i, HttpContext h, Mutations m, ManagementService mg, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.scales.create", i, UserRole.Director, null, null, async () => V1Mapping.Scale(await mg.SaveDefinitionAsync(Actor(h), null, new(i.Name, i.AttributeDefinitions, i.Rules), ct)), 201, ct)));
        api.MapPut("/scales/{id}", async (Guid id, V1ScaleInput i, HttpContext h, Mutations m, ManagementService mg, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.scales.edit", new { id, input = i }, UserRole.Director, "scale", id, async () => V1Mapping.Scale(await mg.SaveDefinitionAsync(Actor(h), id, new(i.Name, i.AttributeDefinitions, i.Rules, i.Version ?? throw V1Mapping.Invalid("version")), ct)), ct: ct)));
        api.MapPost("/scales/{id}/approve", async (Guid id, V1ScaleApprove i, HttpContext h, Mutations m, ManagementService mg, CancellationToken ct) => Result(await m.RunAsync(Actor(h), Key(h), "v1.scales.approve", new { id, input = i }, UserRole.Director, "scale", id, async () => V1Mapping.Scale(await mg.PublishScaleAsync(Actor(h), id, new(i.EffectiveFromUtc ?? default) { Version = i.Version }, ct)), ct: ct)));
        api.MapGet("/audit", async (HttpContext h, V1Queries q, IAccess access, CancellationToken ct) => { await access.RequireAsync(Actor(h), ct, UserRole.Administrator, UserRole.Manager, UserRole.Director); return Page(h.Request, await q.AuditAsync(Actor(h), h.Request.Query["objectType"].FirstOrDefault(), GuidValue(h, "objectId"), Instant(h, "fromUtc"), Instant(h, "toUtc"), ct)); });
        app.MapPost("/api/v1/auth/logout", async (HttpContext h, ApiSessions sessions, CancellationToken ct) => { var token = ApiSessions.ReadToken(h.Request); if (token != null) await sessions.EndAsync(token, ct); else { await h.AuthenticateAsync(WebSession.Scheme).ContinueWith(_ => 0, ct); if (h.User.Identity?.IsAuthenticated == true) { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); await WebSession.SignOutAsync(h, ct); } } return Results.Ok(new { ok = true }); });
    }
    private static DateOnly? Date(HttpContext h, string key) => !h.Request.Query.ContainsKey(key) ? null : DateOnly.TryParseExact(h.Request.Query[key], "yyyy-MM-dd", out var value) && value != default ? value : throw V1Mapping.Invalid(key);
    private static DateOnly RequiredDate(HttpContext h, string key) => Date(h, key) ?? throw V1Mapping.Invalid(key);
    private static Guid? GuidValue(HttpContext h, string key) => !h.Request.Query.ContainsKey(key) ? null : Guid.TryParse(h.Request.Query[key], out var id) && id != Guid.Empty ? id : throw V1Mapping.Invalid(key);
    private static Guid[]? Ids(HttpContext h, string key) => !h.Request.Query.ContainsKey(key) ? null : h.Request.Query[key].SelectMany(x => (x ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)).Select(x => Guid.TryParse(x, out var g) && g != Guid.Empty ? g : throw V1Mapping.Invalid(key)).Distinct().ToArray();
    private static DateTimeOffset? Instant(HttpContext h, string key) => !h.Request.Query.ContainsKey(key) ? null : DateTimeOffset.TryParse(h.Request.Query[key], out var x) ? x.ToUniversalTime() : throw V1Mapping.Invalid(key);
}
