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
builder.Services.AddRazorPages();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddAuthentication(WebSession.Scheme)
    .AddCookie(WebSession.Scheme, options =>
    {
        options.LoginPath = "/Login";
        options.AccessDeniedPath = "/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Cookie.Name = "__Host-Justice";
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Events.OnValidatePrincipal = WebSession.ValidateAsync;
    })
    .AddScheme<AuthenticationSchemeOptions, ApiAuthenticationHandler>(ApiSessions.Scheme, _ => { });
builder.Services.AddAuthorization(options => options.AddPolicy("desktop", policy =>
    policy.AddAuthenticationSchemes(ApiSessions.Scheme).RequireAuthenticatedUser().RequireRole(nameof(UserRole.Employee))));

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
app.MapRazorPages();
app.MapDesktopApi();
app.Run();
