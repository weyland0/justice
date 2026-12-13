using Justice.Web.Data;
using Justice.Web.Infrastructure.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Bootstrap;

internal static class InfrastructureRegistration
{
    public static IServiceCollection AddJusticeInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration["Justice:DataProtectionPath"] is { Length: > 0 } keyPath)
        {
            services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyPath));
        }

        services.AddDbContext<JusticeDb>(options => options.UseNpgsql(configuration.GetConnectionString("Justice") ?? throw new InvalidOperationException("Задайте строку подключения ConnectionStrings__Justice.")));
        services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
        services.AddScoped<ApiSessions>();
        services.AddJusticeAuthentication();
        return services;
    }
}
