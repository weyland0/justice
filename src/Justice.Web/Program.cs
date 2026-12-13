using System.Text.Json.Serialization;
using Justice.Contracts;
using Justice.Web.Api;
using Justice.Web.Data;
using Justice.Web.Services;
using Justice.Web.Workflow;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var initialize = args.Contains("--initialize", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--initialize").ToArray());
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
if (builder.Configuration["Justice:DataProtectionPath"] is { Length: > 0 } keyPath)
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyPath));
builder.Services.AddDbContext<JusticeDb>(options => options.UseNpgsql(
    builder.Configuration.GetConnectionString("Justice") ??
    throw new InvalidOperationException("Задайте строку подключения ConnectionStrings__Justice.")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<CompanyTime>();
builder.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.AddScoped<AccountsService>();
builder.Services.AddScoped<IAccounts>(services => services.GetRequiredService<AccountsService>());
builder.Services.AddScoped<IAccess>(services => services.GetRequiredService<AccountsService>());
builder.Services.AddScoped<ManagementService>();
builder.Services.AddScoped<IManagement>(services => services.GetRequiredService<ManagementService>());
builder.Services.AddScoped<IScaleSelection>(services => services.GetRequiredService<ManagementService>());
builder.Services.AddScoped<IWorkflow, WorkflowService>();
builder.Services.AddScoped<ApiSessions>();
builder.Services.AddScoped<Mutations>();
builder.Services.AddScoped<V1Queries>();
builder.Services.AddAntiforgery(o => o.HeaderName = "X-CSRF-TOKEN");
builder.Services.AddRazorPages();
builder.Services.ConfigureHttpJsonOptions(options =>
    {
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        options.SerializerOptions.RespectNullableAnnotations = true;
        options.SerializerOptions.Converters.Add(new DecimalStringConverter());
        options.SerializerOptions.Converters.Add(new UtcConverter());
    });
builder.Services.AddAuthentication(WebSession.Scheme)
    .AddCookie(WebSession.Scheme, options =>
    {
        options.LoginPath = "/Login";
        options.AccessDeniedPath = "/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = false;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Events.OnRedirectToLogin = c => { if (c.Request.Path.StartsWithSegments("/api")) { c.Response.StatusCode = 401; return Task.CompletedTask; } c.Response.Redirect(c.RedirectUri); return Task.CompletedTask; };
        options.Events.OnRedirectToAccessDenied = c => { if (c.Request.Path.StartsWithSegments("/api")) { c.Response.StatusCode = 403; return Task.CompletedTask; } c.Response.Redirect(c.RedirectUri); return Task.CompletedTask; };
        options.Cookie.Name = "__Host-Justice";
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Events.OnValidatePrincipal = WebSession.ValidateAsync;
    })
    .AddScheme<AuthenticationSchemeOptions, ApiAuthenticationHandler>(ApiSessions.Scheme, _ => { });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("desktop", policy => policy.AddAuthenticationSchemes(ApiSessions.Scheme).RequireAuthenticatedUser().RequireRole(nameof(UserRole.Employee)));
    options.AddPolicy("v1", policy => policy.AddAuthenticationSchemes(ApiSessions.Scheme, WebSession.Scheme).RequireAuthenticatedUser());
});

var app = builder.Build();
if (initialize)
{
    await DatabaseBootstrap.InitializeAsync(app.Services, app.Configuration, app.Environment.IsDevelopment());
    return;
}

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    AllowStatusCode404Response = true,
    ExceptionHandler = async http =>
    {
        var exception = http.Features.Get<IExceptionHandlerFeature>()?.Error;
        var error = exception switch
        {
            JusticeException businessError => businessError,
            Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException => new JusticeException(400, "CSRF_INVALID", "Запрос формы не подтверждён."),
            BadHttpRequestException => new JusticeException(400, "VALIDATION", "Проверьте формат запроса."),
            System.Text.Json.JsonException => new JusticeException(400, "VALIDATION", "Проверьте формат JSON."),
            DbUpdateConcurrencyException => new JusticeException(409, "stale_version",
                "Данные были изменены. Обновите страницу и повторите действие."),
            _ => new JusticeException(500, "server_error", "Не удалось выполнить операцию.")
        };
        http.Response.StatusCode = error.StatusCode;
        if (http.Request.Path.StartsWithSegments("/api"))
            await http.Response.WriteAsJsonAsync(error.Error);
        else
        {
            http.Response.ContentType = "text/plain; charset=utf-8";
            await http.Response.WriteAsync(error.Error.Message);
        }
    }
});
app.UseStatusCodePages(async status =>
{
    var http = status.HttpContext;
    if (!http.Request.Path.StartsWithSegments("/api"))
        return;
    var error = http.Response.StatusCode switch
    {
        400 => new ApiError("bad_request", "Проверьте параметры запроса."),
        401 => new ApiError("session_inactive", "Сеанс завершён. Войдите снова."),
        403 => new ApiError("role_forbidden", "Недостаточно прав для действия."),
        404 => new ApiError("not_found", "Запись не найдена или недоступна."),
        _ => new ApiError("request_failed", "Не удалось выполнить запрос.")
    };
    await http.Response.WriteAsJsonAsync(error);
});
if (!app.Environment.IsDevelopment())
    app.UseHsts();
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (http, next) =>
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
                http.Response.Redirect("/Password");
            return;
        }
    }
    await next();
});
app.MapRazorPages();
app.MapV1Api();
app.Run();
