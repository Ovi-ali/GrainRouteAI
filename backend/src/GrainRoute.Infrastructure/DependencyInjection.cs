using GrainRoute.Application.Abstractions;
using GrainRoute.Domain.Entities;
using GrainRoute.Infrastructure.DataProviders;
using GrainRoute.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GrainRoute.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("Default")
                 ?? throw new InvalidOperationException("Connection string 'Default' is missing.");
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(cs, npg =>
        {
            npg.UseNetTopologySuite();
            npg.EnableRetryOnFailure(3);
            npg.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
        }));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<DemoDataSeeder>();

        services.Configure<SimulationOptions>(config.GetSection("Simulation"));
        if (config.GetValue<bool>("Simulation:EnableSimulatedProvider"))
            services.AddScoped<IWaterwayDataProvider, SimulatedWaterwayProvider>();
        services.AddSingleton<DataIngestionBackgroundService>();
        services.AddHostedService(sp => sp.GetRequiredService<DataIngestionBackgroundService>());
        return services;
    }
}
