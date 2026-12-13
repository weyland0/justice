using Justice.Web.Bootstrap;
using Justice.Web.Data;

var initialize = args.Contains("--initialize", StringComparer.Ordinal);
var serverArguments = args.Where(argument => argument != "--initialize").ToArray();
var builder = WebApplication.CreateBuilder(serverArguments);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services
    .AddJusticeApplication()
    .AddJusticeInfrastructure(builder.Configuration)
    .AddJusticeWeb();

var app = builder.Build();
if (initialize)
{
    await DatabaseBootstrap.InitializeAsync(app.Services, app.Configuration, app.Environment.IsDevelopment());
    return;
}

app.UseJusticePipeline();
app.Run();
