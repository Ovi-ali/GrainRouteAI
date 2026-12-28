using GrainRoute.Api.Infrastructure;
using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Dashboard;
using GrainRoute.Domain.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
public sealed class DashboardController(IAppDbContext db, DashboardService dashboard) : ControllerBase
{
    [HttpGet("kpis")]
    public Task<KpiSummary> Kpis(CancellationToken ct) => dashboard.GetKpisAsync(ct);

    /// <summary>Everything the transportation map draws: segments, locks, terminals, facilities, shipments, disruptions.</summary>
    [HttpGet("map")]
    public async Task<IActionResult> Map(CancellationToken ct)
    {
        var segments = await db.WaterwaySegments.AsNoTracking().Include(s => s.Locks).ToListAsync(ct);
        var terminals = await db.Terminals.AsNoTracking().ToListAsync(ct);
        var facilities = await db.GrainFacilities.AsNoTracking().ToListAsync(ct);
        var disruptions = await db.Disruptions.AsNoTracking().Include(d => d.Lock).Include(d => d.Terminal)
            .Where(d => d.Status == DisruptionStatus.Active).ToListAsync(ct);
        var shipments = await db.Shipments.AsNoTracking().Include(s => s.RouteSegments)
            .Where(s => s.Status != ShipmentStatus.Delivered && s.Status != ShipmentStatus.Cancelled)
            .Select(s => new { s.Id, s.ReferenceNumber, s.Status, s.Mode, s.QuantityTons, s.CurrentRiskLevel, s.OriginTerminalId,
                s.DestinationTerminalId, segmentIds = s.RouteSegments.OrderBy(r => r.Sequence).Select(r => r.WaterwaySegmentId).ToList() })
            .ToListAsync(ct);
        var tById = terminals.ToDictionary(t => t.Id);

        return Ok(new
        {
            segments = segments.Select(s =>
            {
                var worst = disruptions.Where(d => d.WaterwaySegmentId == s.Id).OrderByDescending(d => d.Severity).FirstOrDefault();
                return new { s.Id, s.Code, s.Name, s.NavigationStatus, s.CurrentStageFt, s.StageIsSimulated, coordinates = GeoDto.Line(s.Geometry),
                    worstSeverity = worst?.Severity, disruption = worst?.Title };
            }),
            locks = segments.SelectMany(s => s.Locks).Select(l =>
            {
                var d = disruptions.FirstOrDefault(x => x.LockId == l.Id);
                return new { l.Id, l.Name, l.RiverMile, status = d?.Type == DisruptionType.LockClosure ? NavigationStatus.Closed : l.Status,
                    location = GeoDto.Point(l.Location), disruption = d?.Title, severity = d?.Severity };
            }),
            terminals = terminals.Select(TerminalDto.From),
            facilities = facilities.Select(f => new { f.Id, f.Name, location = GeoDto.Point(f.Location), f.AvailableCapacityTons, f.IsSimulated }),
            shipments = shipments.Select(s => new
            {
                s.Id, s.ReferenceNumber, s.Status, s.Mode, s.QuantityTons, s.CurrentRiskLevel,
                origin = GeoDto.Point(tById.GetValueOrDefault(s.OriginTerminalId)?.Location),
                destination = GeoDto.Point(tById.GetValueOrDefault(s.DestinationTerminalId)?.Location),
                s.segmentIds
            }),
            disruptions = disruptions.Select(d => new
            {
                d.Id, d.Title, d.Type, d.Severity, d.IsSimulated, d.WaterwaySegmentId,
                location = GeoDto.Point(d.Lock?.Location ?? d.Terminal?.Location)
            })
        });
    }
}

[ApiController]
[Route("api/analytics")]
public sealed class AnalyticsController(IAppDbContext db) : ControllerBase
{
    /// <summary>Reporting metrics with date, customer, commodity, route (destination) and mode filters.</summary>
    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] Guid? customerId,
        [FromQuery] int? commodityId, [FromQuery] TransportMode? mode, [FromQuery] Guid? destinationTerminalId, CancellationToken ct)
    {
        var start = from.HasValue ? DateTime.SpecifyKind(from.Value, DateTimeKind.Utc) : DateTime.UtcNow.AddDays(-90);
        var end = to.HasValue ? DateTime.SpecifyKind(to.Value, DateTimeKind.Utc) : DateTime.UtcNow.AddDays(60);
        var q = db.Shipments.AsNoTracking().Where(s => s.PlannedDepartureAt >= start && s.PlannedDepartureAt <= end);
        if (customerId.HasValue) q = q.Where(s => s.CustomerId == customerId);
        if (commodityId.HasValue) q = q.Where(s => s.CommodityId == commodityId);
        if (mode.HasValue) q = q.Where(s => s.Mode == mode);
        if (destinationTerminalId.HasValue) q = q.Where(s => s.DestinationTerminalId == destinationTerminalId);

        var ships = await q.Select(s => new
        {
            s.Id, s.ReferenceNumber, s.QuantityTons, s.TransportationCost, s.Status, s.Mode, s.ExpectedArrivalAt, s.ActualArrivalAt,
            s.DeliveryDeadline, commodity = s.Commodity!.Name, disrupted = db.DisruptionAffectedShipments.Any(a => a.ShipmentId == s.Id)
        }).ToListAsync(ct);
        var ids = ships.Select(s => s.Id).ToList();

        var recs = await db.RecoveryRecommendations.AsNoTracking().Where(r => ids.Contains(r.ShipmentId))
            .Select(r => new { r.Status, extra = r.Scenarios.Where(s => s.Id == r.RecommendedScenarioId).Select(s => (decimal?)s.AdditionalCostVsOriginal).FirstOrDefault(),
                total = r.Scenarios.Where(s => s.Id == r.RecommendedScenarioId).Select(s => (decimal?)s.TotalCost).FirstOrDefault() })
            .ToListAsync(ct);
        var decided = recs.Where(r => r.Status is RecommendationStatus.Approved or RecommendationStatus.Rejected).ToList();
        var approved = decided.Where(r => r.Status == RecommendationStatus.Approved).ToList();

        var firstPredictions = await db.ShipmentRiskAssessments.AsNoTracking().Where(a => ids.Contains(a.ShipmentId))
            .GroupBy(a => a.ShipmentId).Select(g => new { ShipmentId = g.Key, Predicted = g.OrderByDescending(a => a.AssessedAt).Select(a => a.PredictedArrivalAt).First() })
            .ToListAsync(ct);
        var delivered = ships.Where(s => s.Status == ShipmentStatus.Delivered && s.ActualArrivalAt.HasValue).ToList();
        var actualVsPredicted = delivered.Select(s => new
        {
            s.ReferenceNumber, s.ActualArrivalAt,
            predictedArrivalAt = firstPredictions.FirstOrDefault(p => p.ShipmentId == s.Id)?.Predicted ?? s.ExpectedArrivalAt,
            errorHours = Math.Round(((s.ActualArrivalAt!.Value) - (firstPredictions.FirstOrDefault(p => p.ShipmentId == s.Id)?.Predicted ?? s.ExpectedArrivalAt)).TotalHours, 1)
        }).ToList();

        var delays = delivered.Select(s => Math.Max(0, (s.ActualArrivalAt!.Value - s.ExpectedArrivalAt).TotalHours)).ToList();
        var totalTons = ships.Sum(s => s.QuantityTons);
        var disruptionFreq = await db.Disruptions.AsNoTracking().Where(d => d.StartedAt >= start && d.StartedAt <= end)
            .GroupBy(d => d.Type).Select(g => new { type = g.Key, count = g.Count() }).ToListAsync(ct);

        return Ok(new
        {
            period = new { from = start, to = end },
            totalShipments = ships.Count,
            totalDisruptedShipments = ships.Count(s => s.disrupted),
            delayedGrainTons = ships.Where(s => s.Status is ShipmentStatus.Delayed or ShipmentStatus.AtRisk or ShipmentStatus.RecoveryRequired).Sum(s => s.QuantityTons),
            averageDeliveredDelayHours = delays.Count == 0 ? (double?)null : Math.Round(delays.Average(), 1),
            additionalTransportationExpenditure = approved.Sum(r => r.extra ?? 0),
            approvedRecoveryCost = approved.Sum(r => r.total ?? 0),
            transportationCostPerTon = totalTons == 0 ? 0 : Math.Round(ships.Sum(s => s.TransportationCost) / totalTons, 2),
            onTimeDeliveryPct = delivered.Count == 0 ? (decimal?)null : Math.Round(100m * delivered.Count(s => s.ActualArrivalAt <= s.DeliveryDeadline) / delivered.Count, 1),
            disruptionFrequency = disruptionFreq,
            recommendationAcceptancePct = decided.Count == 0 ? (decimal?)null : Math.Round(100m * approved.Count / decided.Count, 1),
            recommendationsDecided = decided.Count,
            actualVsPredicted,
            byCommodity = ships.GroupBy(s => s.commodity).Select(g => new { commodity = g.Key, tons = g.Sum(x => x.QuantityTons), shipments = g.Count() }),
            byMode = ships.GroupBy(s => s.Mode).Select(g => new { mode = g.Key, tons = g.Sum(x => x.QuantityTons), costPerTon = g.Sum(x => x.QuantityTons) == 0 ? 0 : Math.Round(g.Sum(x => x.TransportationCost) / g.Sum(x => x.QuantityTons), 2) })
        });
    }
}
