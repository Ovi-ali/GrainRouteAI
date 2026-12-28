using GrainRoute.Application.Disruptions;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using GrainRoute.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GrainRoute.Infrastructure.DataProviders;

/// <summary>A water-level reading as delivered by a provider, with the provider's own timestamp.</summary>
public sealed record WaterLevelReading(string SegmentCode, decimal StageFt, DateTime ObservedAtUtc, string SourceReference);

/// <summary>
/// Adapter contract for an external waterway data source. Each real source (USACE CWMS, NOAA NWPS, ...)
/// gets its own adapter after its official API documentation, access rules and data format are verified.
/// See docs/DATA_SOURCES.md. Only the simulated adapter exists today - no fake "real" integrations.
/// </summary>
public interface IWaterwayDataProvider
{
    string Name { get; }
    bool IsSimulated { get; }
    Task<IReadOnlyList<WaterLevelReading>> FetchWaterLevelsAsync(CancellationToken ct);
}

public sealed class SimulationOptions
{
    public bool EnableSimulatedProvider { get; set; }
    public int PollMinutes { get; set; } = 30;
    /// <summary>Baseline simulated stages per segment code (feet). Clearly simulated, not live data.</summary>
    public Dictionary<string, decimal> BaselineStages { get; set; } = new();
}

/// <summary>Emits the configured baseline stages, labelled as simulated.</summary>
public sealed class SimulatedWaterwayProvider(IOptions<SimulationOptions> options) : IWaterwayDataProvider
{
    public string Name => "SimulatedWaterwayProvider";
    public bool IsSimulated => true;

    public Task<IReadOnlyList<WaterLevelReading>> FetchWaterLevelsAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        IReadOnlyList<WaterLevelReading> list = options.Value.BaselineStages
            .Select(kv => new WaterLevelReading(kv.Key, kv.Value, now, "simulated-baseline")).ToList();
        return Task.FromResult(list);
    }
}

/// <summary>
/// Polls the registered providers on a schedule. Retries with backoff, logs every attempt, records the last
/// successful update, and never lets a provider failure crash the application.
/// </summary>
public sealed class DataIngestionBackgroundService(
    IServiceScopeFactory scopes, IOptions<SimulationOptions> options, ILogger<DataIngestionBackgroundService> log) : BackgroundService
{
    private const int MaxAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.EnableSimulatedProvider)
        {
            log.LogInformation("No enabled waterway data providers; ingestion job is idle.");
            return;
        }
        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.PollMinutes));
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); // let startup and migrations finish
        while (!stoppingToken.IsCancellationRequested)
        {
            await RunOnceAsync(stoppingToken);
            await Task.Delay(interval, stoppingToken);
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var providers = scope.ServiceProvider.GetServices<IWaterwayDataProvider>();
        foreach (var provider in providers)
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var detection = scope.ServiceProvider.GetRequiredService<DisruptionDetectionService>();
            var status = await db.DataSourceUpdates.FirstOrDefaultAsync(d => d.ProviderName == provider.Name && d.DataType == "WaterLevel", ct);
            if (status is null)
            {
                status = new DataSourceUpdate { ProviderName = provider.Name, DataType = "WaterLevel", IsSimulated = provider.IsSimulated };
                db.DataSourceUpdates.Add(status);
            }
            status.LastAttemptAt = DateTime.UtcNow;

            IReadOnlyList<WaterLevelReading>? readings = null;
            Exception? last = null;
            for (var attempt = 1; attempt <= MaxAttempts && readings is null; attempt++)
            {
                try
                {
                    readings = await provider.FetchWaterLevelsAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    last = ex;
                    log.LogWarning(ex, "Provider {Provider} attempt {Attempt}/{Max} failed", provider.Name, attempt, MaxAttempts);
                    if (attempt < MaxAttempts) await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), ct);
                }
            }

            if (readings is null)
            {
                status.Status = DataSourceStatus.Failed;
                status.Message = $"Failed after {MaxAttempts} attempts: {last?.Message}";
                await db.SaveChangesAsync(ct);
                continue;
            }

            var segments = await db.WaterwaySegments.ToDictionaryAsync(s => s.Code, ct);
            var used = 0;
            foreach (var r in readings)
            {
                if (!segments.TryGetValue(r.SegmentCode, out var seg))
                {
                    log.LogWarning("Provider {Provider} sent unknown segment {Code}", provider.Name, r.SegmentCode);
                    continue;
                }
                try
                {
                    await detection.RecordWaterLevelAsync(seg.Id, r.StageFt, r.ObservedAtUtc,
                        provider.IsSimulated ? $"{provider.Name} (simulated)" : provider.Name, provider.IsSimulated, null, ct);
                    used++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogError(ex, "Processing reading for {Code} failed", r.SegmentCode);
                }
            }
            status.Status = DataSourceStatus.Success;
            status.LastSuccessAt = DateTime.UtcNow;
            status.RecordsReceived = used;
            status.Message = provider.IsSimulated ? "Simulated readings - not live data." : null;
            await db.SaveChangesAsync(ct);
            log.LogInformation("Provider {Provider}: {Count} readings processed", provider.Name, used);
        }
    }
}
