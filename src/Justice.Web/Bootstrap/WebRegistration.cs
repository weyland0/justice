using System.Text.Json.Serialization;
using Justice.Web.Api;
using Justice.Web.Application.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Bootstrap;

internal static class WebRegistration
{
    public static IServiceCollection AddJusticeWeb(this IServiceCollection services)
    {
        services.AddAntiforgery(o => o.HeaderName = "X-CSRF-TOKEN");
        services.AddRazorPages();
        services.ConfigureHttpJsonOptions(options =>
            {
                options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
                options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
                options.SerializerOptions.RespectNullableAnnotations = true;
                options.SerializerOptions.Converters.Add(new DecimalStringConverter());
                options.SerializerOptions.Converters.Add(new UtcConverter());
            });
        services.AddScoped<MutationExecutor>();
        services.AddScoped<TaskListQuery>();
        services.AddScoped<StatisticsQueries>();
        services.AddScoped<PaymentQueries>();
        services.AddScoped<AuditQueries>();
        return services;
    }
}
