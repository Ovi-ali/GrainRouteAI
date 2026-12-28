using System.ComponentModel.DataAnnotations;
using GrainRoute.Api.Infrastructure;
using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Common;
using GrainRoute.Application.Disruptions;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Api.Controllers;

public sealed record SimulateWaterLevelRequest(Guid SegmentId, [Range(-30, 80)] decimal StageFt);
public sealed record SimulateLockClosureRequest(Guid LockId, [Range(0.5, 2000)] decimal ClosureHours, [MaxLength(200)] string? Reason);
public sealed record SimulateLockCongestionRequest(Guid LockId, [Range(0.5, 500)] decimal QueueDelayHours, [Range(0, 500)] int VesselsInQueue);
public sealed record SimulateTerminalCapacityRequest(Guid TerminalId, [Range(0, 100)] decimal UtilizationPct,
    [Range(0, 10_000_000)] decimal AvailableLoadingTonsPerDay, [Range(0, 1000)] int QueueLength);
public sealed record ResolveRequest([MaxLength(500)] string? Reason);

[ApiController]
[Route("api/disruptions")]
public sealed class DisruptionsController(IAppDbContext db, DisruptionDetectionService detection, ICurrentUser current) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] DisruptionStatus? status, [FromQuery] DisruptionType? type,
        [FromQuery] Severity? severity, CancellationToken ct)
    {
        var q = db.Disruptions.AsNoTracking().AsQueryable();
        if (status.HasValue) q = q.Where(d => d.Status == status);
        if (type.HasValue) q = q.Where(d => d.Type == type);
        if (severity.HasValue) q = q.Where(d => d.Severity == severity);
        return Ok(await q.OrderBy(d => d.Status).ThenByDescending(d => d.Severity).ThenByDescending(d => d.StartedAt).Take(200)
            .Select(d => new
            {
                d.Id, d.Title, d.Type, d.Severity, d.Status, d.StartedAt, d.ExpectedEndAt, d.ResolvedAt, d.EstimatedDelayHours,
                d.CapacityReductionPct, d.Source, d.IsSimulated, d.SourceTimestamp, d.RuleCode,
                segment = d.WaterwaySegment != null ? d.WaterwaySegment.Name : null,
                lockName = d.Lock != null ? d.Lock.Name : null,
                terminal = d.Terminal != null ? d.Terminal.Name : null,
                affectedShipments = d.AffectedShipments.Count(),
                affectedTons = d.AffectedShipments.Sum(a => (decimal?)a.AffectedTons) ?? 0
            }).ToListAsync(ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var d = await db.Disruptions.AsNoTracking().Include(x => x.WaterwaySegment).Include(x => x.Lock).Include(x => x.Terminal)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Disruption", id);
        var affected = await db.DisruptionAffectedShipments.AsNoTracking().Where(a => a.DisruptionId == id)
            .Select(a => new
            {
                a.ShipmentId, a.Shipment!.ReferenceNumber, a.Shipment.Status, a.Shipment.QuantityTons, a.Shipment.CurrentRiskLevel,
                a.Shipment.CurrentRiskScore, commodity = a.Shipment.Commodity!.Name, a.AffectedTons, a.EstimatedDelayHours, a.Explanation
            }).ToListAsync(ct);
        return Ok(new
        {
            d.Id, d.Title, d.Type, d.Severity, d.Status, d.StartedAt, d.ExpectedEndAt, d.ResolvedAt, d.EstimatedDelayHours,
            d.CapacityReductionPct, d.Source, d.IsSimulated, d.SourceTimestamp, d.SourceReference, d.RuleCode, d.Explanation,
            isPublic = d.OrganizationId == null,
            segment = d.WaterwaySegment is null ? null : new { d.WaterwaySegment.Id, d.WaterwaySegment.Name, coordinates = GeoDto.Line(d.WaterwaySegment.Geometry) },
            lockInfo = d.Lock is null ? null : new { d.Lock.Id, d.Lock.Name, d.Lock.RiverMile, location = GeoDto.Point(d.Lock.Location) },
            terminal = d.Terminal is null ? null : new { d.Terminal.Id, d.Terminal.Name, location = GeoDto.Point(d.Terminal.Location) },
            affectedShipments = affected
        });
    }

    [HttpPost("{id:guid}/resolve"), Authorize(Policy = Policies.Simulate)]
    public async Task<IActionResult> Resolve(Guid id, ResolveRequest r, CancellationToken ct)
    {
        var outcome = await detection.ResolveAsync(id, current.OrganizationId, r.Reason ?? "Resolved by user.", ct);
        return Ok(new { outcome.Message });
    }
}

/// <summary>
/// Simulation endpoints for testing and demos. Everything created here is stored with IsSimulated = true and is
/// visible only to the caller's organization. It is never shown as live data.
/// </summary>
[ApiController]
[Route("api/simulation")]
[Authorize(Policy = Policies.Simulate)]
public sealed class SimulationController(DisruptionDetectionService detection, IClock clock, ICurrentUser current) : ControllerBase
{
    private const string Source = "User simulation";

    private object Result(DetectionOutcome o) => new
    {
        disruptionId = o.Disruption?.Id, severity = o.Disruption?.Severity, explanation = o.Disruption?.Explanation,
        o.AffectedShipments, o.RecoveryPlansGenerated, o.Message, isSimulated = true
    };

    [HttpPost("water-level")]
    public async Task<IActionResult> WaterLevel(SimulateWaterLevelRequest r, CancellationToken ct) =>
        Ok(Result(await detection.RecordWaterLevelAsync(r.SegmentId, r.StageFt, clock.UtcNow, Source, true, current.OrganizationId, ct)));

    [HttpPost("lock-closure")]
    public async Task<IActionResult> LockClosure(SimulateLockClosureRequest r, CancellationToken ct) =>
        Ok(Result(await detection.RecordLockClosureAsync(r.LockId, r.ClosureHours, r.Reason ?? "", clock.UtcNow, Source, true, current.OrganizationId, ct)));

    [HttpPost("lock-congestion")]
    public async Task<IActionResult> LockCongestion(SimulateLockCongestionRequest r, CancellationToken ct) =>
        Ok(Result(await detection.RecordLockCongestionAsync(r.LockId, r.QueueDelayHours, r.VesselsInQueue, clock.UtcNow, Source, true, current.OrganizationId, ct)));

    [HttpPost("terminal-capacity")]
    public async Task<IActionResult> TerminalCapacity(SimulateTerminalCapacityRequest r, CancellationToken ct) =>
        Ok(Result(await detection.RecordTerminalCapacityAsync(current.OrganizationId, r.TerminalId, r.UtilizationPct,
            r.AvailableLoadingTonsPerDay, r.QueueLength, clock.UtcNow, Source, true, ct)));
}

[ApiController]
[Route("api/data-sources")]
public sealed class DataSourcesController(IAppDbContext db) : ControllerBase
{
    /// <summary>Health of each external data provider, including the last successful update.</summary>
    [HttpGet]
    public async Task<IEnumerable<DataSourceUpdate>> List(CancellationToken ct) =>
        await db.DataSourceUpdates.AsNoTracking().OrderBy(d => d.ProviderName).ToListAsync(ct);
}
