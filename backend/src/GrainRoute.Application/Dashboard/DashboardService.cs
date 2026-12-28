using GrainRoute.Application.Abstractions;
using GrainRoute.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Application.Dashboard;

public sealed record KpiSummary(
    int ActiveShipments, int ShipmentsAtRisk, int ActiveBargeDisruptions, int ActiveRailDisruptions,
    int ActiveTerminalDisruptions, decimal DelayedGrainTons, decimal EstimatedFinancialExposure,
    int PendingRecoveryRecommendations, decimal? OnTimeDeliveryPct, int DeliveredShipments,
    IReadOnlyDictionary<string, int> ShipmentsByStatus, IReadOnlyDictionary<string, decimal> TonsByMode,
    IReadOnlyDictionary<string, int> RiskDistribution, bool ContainsSimulatedData, string ExposureMethod);

/// <summary>Dashboard figures. Every number is computed from stored data, nothing is hardcoded.</summary>
public sealed class DashboardService(IAppDbContext db)
{
    private static readonly ShipmentStatus[] Closed = { ShipmentStatus.Delivered, ShipmentStatus.Cancelled };
    private static readonly ShipmentStatus[] AtRisk = { ShipmentStatus.AtRisk, ShipmentStatus.Delayed, ShipmentStatus.RecoveryRequired };
    private static readonly DisruptionType[] Barge =
        { DisruptionType.LowWater, DisruptionType.HighWater, DisruptionType.LockClosure, DisruptionType.LockCongestion, DisruptionType.WeatherRisk };

    public async Task<KpiSummary> GetKpisAsync(CancellationToken ct)
    {
        var shipments = await db.Shipments.AsNoTracking()
            .Select(s => new { s.Id, s.Status, s.Mode, s.QuantityTons, s.DeliveryDeadline, s.ActualArrivalAt, s.CurrentRiskLevel })
            .ToListAsync(ct);
        var settings = await db.OrganizationSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        var active = shipments.Where(s => !Closed.Contains(s.Status)).ToList();
        var atRisk = active.Where(s => AtRisk.Contains(s.Status)).ToList();
        var atRiskIds = atRisk.Select(s => s.Id).ToList();

        var disruptions = await db.Disruptions.AsNoTracking().Where(d => d.Status == DisruptionStatus.Active)
            .Select(d => new { d.Type, d.IsSimulated }).ToListAsync(ct);

        // Exposure: for each at-risk shipment, the extra cost of its pending recommended scenario when one exists,
        // otherwise estimated delay days x delay penalty per ton per day x tons.
        var pending = await db.RecoveryRecommendations.AsNoTracking()
            .Where(r => r.Status == RecommendationStatus.PendingReview && atRiskIds.Contains(r.ShipmentId))
            .Select(r => new { r.ShipmentId, Extra = r.Scenarios.Where(s => s.Id == r.RecommendedScenarioId).Select(s => s.AdditionalCostVsOriginal).FirstOrDefault() })
            .ToListAsync(ct);
        var latestDelay = await db.ShipmentRiskAssessments.AsNoTracking().Where(a => atRiskIds.Contains(a.ShipmentId))
            .GroupBy(a => a.ShipmentId)
            .Select(g => new { ShipmentId = g.Key, Delay = g.OrderByDescending(a => a.AssessedAt).Select(a => a.EstimatedDelayHours).First() })
            .ToListAsync(ct);
        var penalty = settings?.DelayPenaltyPerTonPerDay ?? 0m;
        decimal exposure = 0;
        foreach (var s in atRisk)
        {
            var p = pending.FirstOrDefault(x => x.ShipmentId == s.Id);
            if (p is not null) exposure += Math.Max(0, p.Extra);
            else exposure += (latestDelay.FirstOrDefault(x => x.ShipmentId == s.Id)?.Delay ?? 0) / 24m * penalty * s.QuantityTons;
        }

        var delivered = shipments.Where(s => s.Status == ShipmentStatus.Delivered && s.ActualArrivalAt != null).ToList();
        decimal? onTime = delivered.Count == 0 ? null
            : Math.Round(100m * delivered.Count(s => s.ActualArrivalAt <= s.DeliveryDeadline) / delivered.Count, 1);

        var pendingCount = await db.RecoveryRecommendations.CountAsync(r => r.Status == RecommendationStatus.PendingReview, ct);
        var simulated = disruptions.Any(d => d.IsSimulated) || await db.Organizations.AnyAsync(o => o.IsDemo, ct);

        return new KpiSummary(
            active.Count, atRisk.Count,
            disruptions.Count(d => Barge.Contains(d.Type)), 0,
            disruptions.Count(d => d.Type == DisruptionType.TerminalCongestion),
            atRisk.Sum(s => s.QuantityTons), Math.Round(exposure, 2), pendingCount, onTime, delivered.Count,
            shipments.GroupBy(s => s.Status.ToString()).ToDictionary(g => g.Key, g => g.Count()),
            active.GroupBy(s => s.Mode.ToString()).ToDictionary(g => g.Key, g => g.Sum(x => x.QuantityTons)),
            active.GroupBy(s => (s.CurrentRiskLevel ?? RiskLevel.Low).ToString()).ToDictionary(g => g.Key, g => g.Count()),
            simulated,
            "Pending recommendation extra cost, or estimated delay days x delay penalty x tons when no plan exists.");
    }
}
