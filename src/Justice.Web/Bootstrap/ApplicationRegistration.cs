using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Application.Accounts;
using Justice.Web.Application.Common;
using Justice.Web.Application.Payments;
using Justice.Web.Application.Scales;
using Justice.Web.Application.Statistics;
using Justice.Web.Application.Tasks;
using Justice.Web.Data;
using Justice.Web.Infrastructure.Time;

namespace Justice.Web.Bootstrap;

public static class ApplicationRegistration
{
    public static IServiceCollection AddJusticeApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<CompanyTime>();
        services.AddScoped<AccountsService>();
        services.AddScoped<IAccounts>(provider => provider.GetRequiredService<AccountsService>());
        services.AddScoped<IAccess>(provider => provider.GetRequiredService<AccountsService>());
        services.AddScoped<ManagementAudit>();
        services.AddScoped<ScaleService>();
        services.AddScoped<IScales>(provider => provider.GetRequiredService<ScaleService>());
        services.AddScoped<IScaleSelection>(provider => provider.GetRequiredService<ScaleService>());
        services.AddScoped<StatisticsScope>();
        services.AddScoped<StatisticsService>();
        services.AddScoped<IStatistics>(provider => provider.GetRequiredService<StatisticsService>());
        services.AddScoped<PaymentService>();
        services.AddScoped<IPayments>(provider => provider.GetRequiredService<PaymentService>());
        services.AddScoped<TaskStorage>();
        services.AddScoped<TaskQueryService>();
        services.AddScoped<TaskAssignmentService>();
        services.AddScoped<TaskMutationExecutor>();
        services.AddScoped<TaskTimerService>();
        services.AddScoped<TaskReportService>();
        services.AddScoped<TaskIntervalService>();
        services.AddScoped<IWorkflow, TaskWorkflowService>();
        return services;
    }
}
