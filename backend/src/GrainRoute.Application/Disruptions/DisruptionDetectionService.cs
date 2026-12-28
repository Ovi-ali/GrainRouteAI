using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Common;
using GrainRoute.Application.Network;
using GrainRoute.Application.Notifications;
using GrainRoute.Application.Recovery;
using GrainRoute.Application.Risk;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GrainRoute.Application.Disruptions;

public sealed record DetectionOutcome(Disruption? Disruption, int AffectedShipments, int RecoveryPlansGenerated, string Message);

/// <summary>
/// Rule-based disruption detection engine.
/// Flow: observation/event -> business rule -> disruption (with explanation) -> affected shipments -> risk -> recovery.
/// Public-source data (organizationId == null) affects every organization's shipments; simulated data stays
/// private to the organization that created it.
/// </summary>
public sealed class DisruptionDetectionService(
    IAppDbContext db, IOptions<DisruptionRuleOptions> options, RiskAssessmentService risk, RecoveryService recovery,
    NotificationService notifications, AuditService audit, IClock clock, ILogger<DisruptionDetectionService> log)
{
    private readonly DisruptionRuleOptions _rules = options.Value;

    private static readonly ShipmentStatus[] Open =
    {
        ShipmentStatus.Planned, ShipmentStatus.Scheduled, ShipmentStatus.InTransit, ShipmentStatus.AtRisk,
        ShipmentStatus.Delayed, ShipmentStatus.RecoveryRequired
    };

    public async Task<DetectionOutcome> RecordWaterLevelAsync(Guid segmentId, decimal stageFt, DateTime observedAt,
        string source, bool isSimulated, Guid? organizationId, CancellationToken ct)
    {
        var seg = await db.WaterwaySegments.FirstOrDefaultAsync(s => s.Id == segmentId, ct)
            ?? throw new NotFoundException("Waterway segment", segmentId);
        db.WaterLevelObservations.Add(new WaterLevelObservation
        {
            WaterwaySegmentId = seg.Id, GaugeName = seg.ReferenceGauge ?? seg.Name, StageFt = stageFt,
            ObservedAt = observedAt, Source = source, IsSimulated = isSimulated, OrganizationId = organizationId
        });
        if (organizationId is null)
        {
            // Only public readings update the shared segment; simulations must not leak to other organizations.
            seg.CurrentStageFt = stageFt;
            seg.StageObservedAt = observedAt;
            seg.StageIsSimulated = isSimulated;
        }

        var finding = DisruptionRules.EvaluateWaterLevel(seg, stageFt, _rules);
        var existing = await db.Disruptions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.WaterwaySegmentId == seg.Id && d.Status == DisruptionStatus.Active
                && (d.Type == DisruptionType.LowWater || d.Type == DisruptionType.HighWater)
                && d.OrganizationId == organizationId, ct);

        if (finding is null)
        {
            if (existing is not null)
            {
                var msg = $"Stage {stageFt:0.0} ft is back within normal limits.";
                await ResolveInternalAsync(existing, msg, ct);
                return new DetectionOutcome(existing, 0, 0, $"Disruption resolved. {msg}");
            }
            await db.SaveChangesAsync(ct);
            return new DetectionOutcome(null, 0, 0, $"Stage {stageFt:0.0} ft is within normal limits. No disruption.");
        }

        var title = finding.Type == DisruptionType.LowWater
            ? $"Low water on {seg.Name} ({stageFt:0.0} ft)" : $"High water on {seg.Name} ({stageFt:0.0} ft)";
        var disruption = existing ?? new Disruption
        {
            OrganizationId = organizationId, WaterwaySegmentId = seg.Id, StartedAt = observedAt
        };
        Apply(disruption, finding, title, source, isSimulated, observedAt, null,
            $"gauge={seg.ReferenceGauge}; stageFt={stageFt}; observedAt={observedAt:O}");
        disruption.WaterwaySegment = seg;
        if (existing is null) db.Disruptions.Add(disruption);
        return await ProcessAsync(disruption, ct);
    }

    public async Task<DetectionOutcome> RecordLockClosureAsync(Guid lockId, decimal closureHours, string reason, DateTime startAt,
        string source, bool isSimulated, Guid? organizationId, CancellationToken ct)
    {
        if (closureHours <= 0) throw RequestValidationException.Single("closureHours", "Closure hours must be greater than zero.");
        var @lock = await db.Locks.Include(l => l.WaterwaySegment).FirstOrDefaultAsync(l => l.Id == lockId, ct)
            ?? throw new NotFoundException("Lock", lockId);
        var finding = DisruptionRules.EvaluateLockClosure(@lock.Name, closureHours, _rules);
        var disruption = new Disruption
        {
            OrganizationId = organizationId, LockId = @lock.Id, Lock = @lock, WaterwaySegmentId = @lock.WaterwaySegmentId,
            WaterwaySegment = @lock.WaterwaySegment, StartedAt = startAt, ExpectedEndAt = startAt.AddHours((double)closureHours)
        };
        Apply(disruption, finding, $"{@lock.Name} closed ({closureHours:0} h)" + (string.IsNullOrWhiteSpace(reason) ? "" : $" - {reason}"),
            source, isSimulated, startAt, disruption.ExpectedEndAt, $"lock={@lock.Name}; closureHours={closureHours}; reason={reason}");
        if (organizationId is null) @lock.Status = NavigationStatus.Closed;
        db.Disruptions.Add(disruption);
        return await ProcessAsync(disruption, ct);
    }

    public async Task<DetectionOutcome> RecordLockCongestionAsync(Guid lockId, decimal queueDelayHours, int vesselsInQueue,
        DateTime observedAt, string source, bool isSimulated, Guid? organizationId, CancellationToken ct)
    {
        if (queueDelayHours <= 0) throw RequestValidationException.Single("queueDelayHours", "Queue delay must be greater than zero.");
        var @lock = await db.Locks.Include(l => l.WaterwaySegment).FirstOrDefaultAsync(l => l.Id == lockId, ct)
            ?? throw new NotFoundException("Lock", lockId);
        var finding = DisruptionRules.EvaluateLockCongestion(@lock.Name, queueDelayHours, _rules);
        var disruption = new Disruption
        {
            OrganizationId = organizationId, LockId = @lock.Id, Lock = @lock, WaterwaySegmentId = @lock.WaterwaySegmentId,
            WaterwaySegment = @lock.WaterwaySegment, StartedAt = observedAt, ExpectedEndAt = observedAt.AddHours((double)queueDelayHours)
        };
        Apply(disruption, finding, $"Congestion at {@lock.Name}: {vesselsInQueue} vessels waiting", source, isSimulated,
            observedAt, disruption.ExpectedEndAt, $"lock={@lock.Name}; queueDelayHours={queueDelayHours}; vessels={vesselsInQueue}");
        db.Disruptions.Add(disruption);
        return await ProcessAsync(disruption, ct);
    }

    public async Task<DetectionOutcome> RecordTerminalCapacityAsync(Guid organizationId, Guid terminalId, decimal utilizationPct,
        decimal availableLoadingTonsPerDay, int queueLength, DateTime observedAt, string source, bool isSimulated, CancellationToken ct)
    {
        var terminal = await db.Terminals.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.Id == terminalId && t.OrganizationId == organizationId, ct)
            ?? throw new NotFoundException("Terminal", terminalId);
        db.TerminalCapacitySnapshots.Add(new TerminalCapacitySnapshot
        {
            OrganizationId = organizationId, TerminalId = terminalId, UtilizationPct = utilizationPct,
            AvailableLoadingTonsPerDay = availableLoadingTonsPerDay, QueueLength = queueLength, ObservedAt = observedAt,
            Source = source, IsSimulated = isSimulated
        });

        var finding = DisruptionRules.EvaluateTerminalCongestion(terminal.Name, utilizationPct, _rules);
        var existing = await db.Disruptions.IgnoreQueryFilters().FirstOrDefaultAsync(d => d.TerminalId == terminalId
            && d.Status == DisruptionStatus.Active && d.Type == DisruptionType.TerminalCongestion, ct);
        if (finding is null)
        {
            terminal.OperatingStatus = OperatingStatus.Operational;
            if (existing is not null)
            {
                await ResolveInternalAsync(existing, $"Utilization {utilizationPct:0}% is below the congestion threshold.", ct);
                return new DetectionOutcome(existing, 0, 0, "Terminal congestion resolved.");
            }
            await db.SaveChangesAsync(ct);
            return new DetectionOutcome(null, 0, 0, $"Utilization {utilizationPct:0}% is normal. No disruption.");
        }

        terminal.OperatingStatus = OperatingStatus.Congested;
        var disruption = existing ?? new Disruption { OrganizationId = organizationId, TerminalId = terminalId, StartedAt = observedAt };
        disruption.Terminal = terminal;
        Apply(disruption, finding, $"Congestion at {terminal.Name} ({utilizationPct:0}% utilized)", source, isSimulated, observedAt,
            observedAt.AddHours((double)finding.DelayHours), $"terminal={terminal.Name}; utilizationPct={utilizationPct}; queue={queueLength}");
        if (existing is null) db.Disruptions.Add(disruption);
        return await ProcessAsync(disruption, ct);
    }

    public async Task<DetectionOutcome> ResolveAsync(Guid disruptionId, Guid organizationId, string reason, CancellationToken ct)
    {
        var d = await db.Disruptions.IgnoreQueryFilters().Include(x => x.Lock)
            .FirstOrDefaultAsync(x => x.Id == disruptionId && (x.OrganizationId == organizationId || x.OrganizationId == null), ct)
            ?? throw new NotFoundException("Disruption", disruptionId);
        if (d.OrganizationId is null)
            throw new BusinessRuleException("Public-source disruptions are resolved by their data source, not manually.");
        if (d.Status == DisruptionStatus.Resolved) throw new BusinessRuleException("Disruption is already resolved.");
        await ResolveInternalAsync(d, reason, ct);
        return new DetectionOutcome(d, 0, 0, "Disruption resolved and affected shipments re-assessed.");
    }

    private void Apply(Disruption d, RuleFinding f, string title, string source, bool simulated, DateTime sourceTs,
        DateTime? expectedEnd, string sourceRef)
    {
        d.Type = f.Type;
        d.Severity = f.Severity;
        d.Title = title;
        d.EstimatedDelayHours = f.DelayHours;
        d.CapacityReductionPct = f.CapacityReductionPct;
        d.RuleCode = f.RuleCode;
        d.Explanation = f.Explanation;
        d.Source = source;
        d.IsSimulated = simulated;
        d.SourceTimestamp = sourceTs;
        d.SourceReference = sourceRef;
        if (expectedEnd.HasValue) d.ExpectedEndAt = expectedEnd;
        else if (d.Type is DisruptionType.LowWater or DisruptionType.HighWater)
            d.ExpectedEndAt = null; // unknown until the river recovers
    }

    private async Task ResolveInternalAsync(Disruption d, string reason, CancellationToken ct)
    {
        d.Status = DisruptionStatus.Resolved;
        d.ResolvedAt = clock.UtcNow;
        d.Explanation += $"\nResolved: {reason}";
        if (d.Lock is not null && d.OrganizationId is null) d.Lock.Status = NavigationStatus.Open;
        audit.Log("DisruptionResolved", nameof(Disruption), d.Id.ToString(), new { reason }, d.OrganizationId);
        await db.SaveChangesAsync(ct);

        var affected = await db.DisruptionAffectedShipments.IgnoreQueryFilters()
            .Where(a => a.DisruptionId == d.Id).Select(a => new { a.OrganizationId, a.ShipmentId }).ToListAsync(ct);
        foreach (var a in affected) await risk.AssessAsync(a.OrganizationId, a.ShipmentId, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Links affected shipments, re-scores them, and generates recovery plans where needed.</summary>
    private async Task<DetectionOutcome> ProcessAsync(Disruption d, CancellationToken ct)
    {
        audit.Log("DisruptionDetected", nameof(Disruption), d.Id.ToString(),
            new { d.Type, d.Severity, d.RuleCode, d.IsSimulated, d.Source }, d.OrganizationId);
        await db.SaveChangesAsync(ct);

        var query = db.Shipments.IgnoreQueryFilters()
            .Include(s => s.OriginTerminal).Include(s => s.DestinationTerminal).Include(s => s.RouteSegments)
            .Where(s => Open.Contains(s.Status));
        if (d.OrganizationId is { } orgId) query = query.Where(s => s.OrganizationId == orgId);
        var candidates = await query.ToListAsync(ct);

        var alreadyLinked = (await db.DisruptionAffectedShipments.IgnoreQueryFilters()
            .Where(a => a.DisruptionId == d.Id).Select(a => a.ShipmentId).ToListAsync(ct)).ToHashSet();

        var affected = new List<Shipment>();
        foreach (var s in candidates)
        {
            var routeIds = s.RouteSegments.Select(r => r.WaterwaySegmentId).ToList();
            if (!RouteImpact.AffectsRoute(d, routeIds, s.OriginTerminal!, s.DestinationTerminal!)) continue;
            affected.Add(s);
            if (alreadyLinked.Contains(s.Id)) continue;
            db.DisruptionAffectedShipments.Add(new DisruptionAffectedShipment
            {
                OrganizationId = s.OrganizationId, DisruptionId = d.Id, ShipmentId = s.Id, AffectedTons = s.QuantityTons,
                EstimatedDelayHours = DelayCalculator.EffectiveDelayHours(d, DelayCalculator.ShipmentStart(s, clock.UtcNow)),
                Explanation = d.Type == DisruptionType.TerminalCongestion
                    ? $"Shipment uses {d.Terminal?.Name} as {(s.OriginTerminalId == d.TerminalId ? "origin" : "destination")}."
                    : $"Shipment route passes {(d.Lock?.Name ?? d.WaterwaySegment?.Name)}."
            });
            db.ShipmentEvents.Add(new ShipmentEvent
            {
                OrganizationId = s.OrganizationId, ShipmentId = s.Id, EventType = "DisruptionDetected", OccurredAt = clock.UtcNow,
                Description = $"Affected by: {d.Title} ({d.Severity})."
            });
        }
        await db.SaveChangesAsync(ct);

        foreach (var orgGroup in affected.GroupBy(s => s.OrganizationId))
            await notifications.NotifyAsync(orgGroup.Key, "NewDisruption", d.Severity,
                (d.IsSimulated ? "[SIMULATED] " : "") + d.Title,
                $"{orgGroup.Count()} shipment(s), {orgGroup.Sum(s => s.QuantityTons):N0} t affected. {d.Explanation}",
                $"/disruptions/{d.Id}", ct);

        var plans = 0;
        foreach (var s in affected)
        {
            var assessment = await risk.AssessAsync(s.OrganizationId, s.Id, ct);
            await db.SaveChangesAsync(ct);
            if (assessment.Level >= RiskLevel.High || assessment.PredictedArrivalAt > s.DeliveryDeadline)
            {
                try
                {
                    await recovery.GenerateAsync(s.OrganizationId, s.Id, d.Id, ct);
                    plans++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A failed optimization must not stop detection for other shipments.
                    log.LogError(ex, "Recovery generation failed for shipment {ShipmentId}", s.Id);
                }
            }
        }
        await db.SaveChangesAsync(ct);
        log.LogInformation("Disruption {Id} ({Type}/{Severity}) affected {Count} shipment(s); {Plans} recovery plan(s).",
            d.Id, d.Type, d.Severity, affected.Count, plans);
        return new DetectionOutcome(d, affected.Count, plans,
            $"{d.Severity} {d.Type} detected. {affected.Count} shipment(s) affected, {plans} recovery plan(s) generated.");
    }
}
