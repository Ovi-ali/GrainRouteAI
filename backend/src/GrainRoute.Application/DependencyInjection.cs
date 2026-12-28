using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Dashboard;
using GrainRoute.Application.Disruptions;
using GrainRoute.Application.Notifications;
using GrainRoute.Application.Recovery;
using GrainRoute.Application.Risk;
using GrainRoute.Application.Shipments;
using GrainRoute.Optimization;
using GrainRoute.Prediction;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GrainRoute.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<DisruptionRuleOptions>(config.GetSection("DisruptionRules"));
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IRiskModel, RulesRiskModel>();
        services.AddSingleton<IRecoveryOptimizer, RecoveryOptimizer>();
        services.AddScoped<NotificationService>();
        services.AddScoped<AuditService>();
        services.AddScoped<RiskAssessmentService>();
        services.AddScoped<RecoveryService>();
        services.AddScoped<DisruptionDetectionService>();
        services.AddScoped<ShipmentService>();
        services.AddScoped<DashboardService>();
        return services;
    }
}
