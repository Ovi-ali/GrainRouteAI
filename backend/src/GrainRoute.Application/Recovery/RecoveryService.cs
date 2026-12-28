using System.Text.Json;
using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Common;
using GrainRoute.Application.Notifications;
using GrainRoute.Application.Risk;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using GrainRoute.Optimization;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Application.Recovery;

public sealed class RecoveryService(
    IAppDbContext db, IRecoveryOptimizer optimizer, RiskAssessmentService risk,
    NotificationService notifications, AuditService audit, IClock clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Builds options from recorded data, runs the optimizer, and stores one scenario per option plus the optimized
    /// mix. Older pending recommendations for the same shipment are marked Superseded. Saves changes.
    /// </summary>
    public async Task<RecoveryRecommendation> GenerateAsync(Guid organizationId, Guid shipmentId, Guid? triggerDisruptionId,
        CancellationToken ct)
    {
        var now = clock.UtcNow;
        var shipment = await db.Shipments.IgnoreQueryFilters()
            .Include(s => s.OriginTerminal).Include(s => s.DestinationTerminal).Include(s => s.Commodity)
            .Include(s => s.RouteSegments).ThenInclude(r => r.WaterwaySegment)
            .FirstOrDefaultAsync(s => s.Id == shipmentId && s.OrganizationId == organizationId, ct)
            ?? throw new NotFoundException("Shipment", shipmentId);
        if (shipment.Status is ShipmentStatus.Delivered or ShipmentStatus.Cancelled)
            throw new BusinessRuleException($"Shipment is {shipment.Status}; recovery planning is not possible.");

        var settings = await db.OrganizationSettings.IgnoreQueryFilters().FirstAsync(x => x.OrganizationId == organizationId, ct);
        var routeDisruptions = await risk.ActiveDisruptionsForAsync(organizationId, shipmentId, ct);
        var allActive = await db.Disruptions.IgnoreQueryFilters().Include(d => d.Lock).Include(d => d.WaterwaySegment)
            .Where(d => d.Status == DisruptionStatus.Active && (d.OrganizationId == null || d.OrganizationId == organizationId))
            .ToListAsync(ct);
        var rates = await db.TransportationRates.IgnoreQueryFilters().Where(r => r.OrganizationId == organizationId).ToListAsync(ct);
        var offers = await db.CapacityOffers.IgnoreQueryFilters().Include(o => o.ToTerminal)
            .Where(o => o.OrganizationId == organizationId).ToListAsync(ct);
        var corridors = await db.RailCorridors.IgnoreQueryFilters().Where(r => r.OrganizationId == organizationId).ToListAsync(ct);
        var terminals = await db.Terminals.IgnoreQueryFilters().Where(t => t.OrganizationId == organizationId).ToListAsync(ct);
        var segments = await db.WaterwaySegments.ToListAsync(ct);

        var candidates = RecoveryCandidateBuilder.Build(new CandidateContext(shipment, shipment.Commodity!.Code, settings,
            routeDisruptions, allActive, rates, offers, corridors, terminals, segments, now));

        var request = new OptimizeRequest
        {
            ShipmentId = shipment.Id, QuantityTons = shipment.QuantityTons, DeliveryDeadline = shipment.DeliveryDeadline,
            HardDeadline = shipment.Commitment == DeliveryCommitment.Hard,
            DelayPenaltyPerTonPerDay = settings.DelayPenaltyPerTonPerDay,
            OriginalTotalCost = shipment.TransportationCost,
            AllowUnconfirmedCapacity = settings.AllowUnconfirmedCapacity,
            Options = candidates.Options
        };
        var result = optimizer.Optimize(request);

        foreach (var old in await db.RecoveryRecommendations.IgnoreQueryFilters()
                     .Where(r => r.ShipmentId == shipmentId && r.OrganizationId == organizationId
                                 && (r.Status == RecommendationStatus.PendingReview || r.Status == RecommendationStatus.NoFeasibleOption))
                     .ToListAsync(ct))
            old.Status = RecommendationStatus.Superseded;

        var rec = new RecoveryRecommendation
        {
            OrganizationId = organizationId, ShipmentId = shipmentId, TriggerDisruptionId = triggerDisruptionId,
            GeneratedAt = now, SolverStatus = result.Status,
            Status = result.Plan is null ? RecommendationStatus.NoFeasibleOption : RecommendationStatus.PendingReview,
            Explanation = string.Join("\n", result.Explanation.Concat(candidates.Notes)),
            InputsJson = JsonSerializer.Serialize(new
            {
                request,
                settings = new
                {
                    settings.DelayPenaltyPerTonPerDay, settings.StorageCostPerTonPerDay, settings.TransshipmentCostPerTon,
                    settings.HandlingCostPerTon, settings.BargeMilesPerDay, settings.RailMilesPerDay, settings.TruckMilesPerDay,
                    settings.AllowUnconfirmedCapacity
                },
                rates = rates.Select(r => new { r.Mode, r.RatePerTonMile, r.FixedCostPerTon, r.Source, r.IsSimulated }),
                solver = result.Solver
            }, Json)
        };
        db.RecoveryRecommendations.Add(rec);

        var originalCost = shipment.TransportationCost;
        var scenarioByOption = new Dictionary<string, RecoveryScenario>();
        foreach (var e in result.Evaluations)
        {
            var opt = candidates.Options.First(o => o.Id == e.OptionId);
            var scenario = ScenarioFromEvaluation(organizationId, rec.Id, e, opt, shipment, originalCost);
            scenarioByOption[e.OptionId] = scenario;
            rec.Scenarios.Add(scenario);
        }

        if (result.Plan is { } plan)
        {
            var single = plan.Allocations.Count == 1 ? scenarioByOption[plan.Allocations[0].OptionId] : null;
            RecoveryScenario best;
            if (single is not null && single.IsFeasible)
            {
                best = single; // the cheapest plan is one option on its own
            }
            else
            {
                best = new RecoveryScenario
                {
                    OrganizationId = organizationId, RecommendationId = rec.Id,
                    Name = "Optimized mix: " + string.Join(" + ", plan.Allocations.Select(a => a.Name)),
                    Kind = RecoveryOptionKind.OptimizedMix, IsFeasible = true,
                    FeasibilityNotes = plan.AllCapacityConfirmed ? "All capacity confirmed." : "Some capacity is NOT confirmed.",
                    AvailableCapacityTons = plan.Allocations.Sum(a => a.Tons),
                    AllocationsJson = JsonSerializer.Serialize(plan.Allocations, Json),
                    Explanation = string.Join("\n", result.Explanation)
                };
                ApplyCost(best, plan.Cost, originalCost, plan.ExpectedDeliveryAt, shipment, plan.MeetsDeadline, plan.AllCapacityConfirmed);
                rec.Scenarios.Add(best);
            }
            rec.RecommendedScenarioId = best.Id;
        }

        var rank = 1;
        foreach (var s in rec.Scenarios.OrderByDescending(s => s.Id == rec.RecommendedScenarioId)
                     .ThenByDescending(s => s.IsFeasible).ThenBy(s => s.TotalCost))
            s.Rank = rank++;

        db.ShipmentEvents.Add(new ShipmentEvent
        {
            OrganizationId = organizationId, ShipmentId = shipmentId, EventType = "RecoveryGenerated", OccurredAt = now,
            Description = result.Plan is null ? "Recovery analysis found no feasible option." :
                $"Recovery analysis produced {rec.Scenarios.Count} scenarios; recommended total cost ${result.Plan.Cost.Total:N2}."
        });
        await notifications.NotifyAsync(organizationId, "RecoveryRecommendation",
            result.Plan is null ? Severity.Critical : Severity.High,
            result.Plan is null ? $"No feasible recovery for {shipment.ReferenceNumber}" : $"Recovery plan ready for {shipment.ReferenceNumber}",
            result.Explanation.FirstOrDefault() ?? "", $"/shipments/{shipmentId}/recovery", ct);
        audit.Log("RecoveryGenerated", nameof(RecoveryRecommendation), rec.Id.ToString(),
            new { shipmentId, result.Status, scenarios = rec.Scenarios.Count }, organizationId);

        await db.SaveChangesAsync(ct);
        return rec;
    }

    private static RecoveryScenario ScenarioFromEvaluation(Guid orgId, Guid recId, OptionEvaluation e, RecoveryOption opt,
        Shipment shipment, decimal originalCost)
    {
        var s = new RecoveryScenario
        {
            OrganizationId = orgId, RecommendationId = recId, Name = e.Name,
            Kind = Enum.TryParse<RecoveryOptionKind>(e.Kind, out var k) ? k : RecoveryOptionKind.ContinueOriginal,
            IsFeasible = e.FeasibleAlone,
            FeasibilityNotes = e.Reasons.Count == 0 ? "Feasible on its own." : string.Join(" ", e.Reasons),
            AvailableCapacityTons = e.CapacityTons ?? 0, CapacityConfirmed = e.CapacityConfirmed,
            ExpectedDeliveryAt = e.ExpectedDeliveryAt,
            AllocationsJson = JsonSerializer.Serialize(new[]
            {
                new { optionId = e.OptionId, name = e.Name, modes = opt.Modes, tons = e.FeasibleAlone ? shipment.QuantityTons : 0m,
                      capacityConfirmed = e.CapacityConfirmed }
            }, Json),
            Explanation = opt.Notes
        };
        if (e.Cost is { } cost)
            ApplyCost(s, cost, originalCost, e.ExpectedDeliveryAt, shipment, e.DaysLate == 0, e.CapacityConfirmed);
        else
        {
            s.EstimatedDelayHours = Math.Max(0, (decimal)(e.ExpectedDeliveryAt - shipment.ExpectedArrivalAt).TotalHours);
            s.MeetsDeadline = e.DaysLate == 0;
        }
        return s;
    }

    private static void ApplyCost(RecoveryScenario s, CostBreakdown c, decimal originalCost, DateTime delivery,
        Shipment shipment, bool meetsDeadline, bool confirmed)
    {
        s.TransportCost = c.Transport + c.Fixed;
        s.TransshipmentCost = c.Transshipment;
        s.HandlingCost = c.Handling;
        s.StorageCost = c.Storage;
        s.DelayPenalty = c.DelayPenalty;
        s.TotalCost = c.Total;
        s.AdditionalCostVsOriginal = Math.Round(c.Total - originalCost, 2);
        s.ExpectedDeliveryAt = delivery;
        s.EstimatedDelayHours = Math.Round(Math.Max(0, (decimal)(delivery - shipment.ExpectedArrivalAt).TotalHours), 1);
        s.MeetsDeadline = meetsDeadline;
        s.CapacityConfirmed = confirmed;
    }

    /// <summary>
    /// Records a human decision. Approval updates the shipment plan in GrainRoute only; nothing is booked with carriers
    /// automatically - the dispatcher still confirms bookings. Saves changes.
    /// </summary>
    public async Task<RecoveryRecommendation> DecideAsync(Guid organizationId, Guid recommendationId, Guid userId,
        bool approve, Guid? scenarioId, string? comment, CancellationToken ct)
    {
        var rec = await db.RecoveryRecommendations.Include(r => r.Scenarios).Include(r => r.Shipment)
            .FirstOrDefaultAsync(r => r.Id == recommendationId && r.OrganizationId == organizationId, ct)
            ?? throw new NotFoundException("Recommendation", recommendationId);
        if (rec.Status != RecommendationStatus.PendingReview)
            throw new BusinessRuleException($"Recommendation is {rec.Status}; only PendingReview can be decided.");

        var now = clock.UtcNow;
        var shipment = rec.Shipment!;
        rec.DecidedAt = now;
        rec.DecidedByUserId = userId;
        rec.DecisionComment = comment;

        if (approve)
        {
            var chosenId = scenarioId ?? rec.RecommendedScenarioId
                ?? throw new BusinessRuleException("No scenario to approve.");
            var chosen = rec.Scenarios.FirstOrDefault(s => s.Id == chosenId)
                ?? throw new NotFoundException("Scenario", chosenId);
            if (!chosen.IsFeasible) throw new BusinessRuleException("The selected scenario is not feasible and cannot be approved.");

            rec.Status = RecommendationStatus.Approved;
            rec.RecommendedScenarioId = chosen.Id;
            var modes = JsonSerializer.Deserialize<List<AllocationView>>(chosen.AllocationsJson, Json)!
                .Where(a => a.Tons > 0).SelectMany(a => a.Modes).Distinct().ToList();
            var oldMode = shipment.Mode;
            shipment.Mode = modes.Count == 1 && Enum.TryParse<TransportMode>(modes[0], out var m) ? m : TransportMode.Multimodal;
            shipment.ExpectedArrivalAt = chosen.ExpectedDeliveryAt ?? shipment.ExpectedArrivalAt;
            shipment.TransportationCost = chosen.TotalCost - chosen.DelayPenalty;
            var oldStatus = shipment.Status;
            shipment.Status = chosen.MeetsDeadline
                ? (shipment.Status == ShipmentStatus.InTransit ? ShipmentStatus.InTransit : ShipmentStatus.Scheduled)
                : ShipmentStatus.Delayed;
            if (chosen.MeetsDeadline) shipment.CurrentRiskLevel = RiskLevel.Low;

            db.ShipmentEvents.Add(new ShipmentEvent
            {
                OrganizationId = organizationId, ShipmentId = shipment.Id, EventType = "RecoveryApproved", OccurredAt = now, UserId = userId,
                Description = $"Approved '{chosen.Name}'. Mode {oldMode} -> {shipment.Mode}, status {oldStatus} -> {shipment.Status}, " +
                              $"new expected arrival {shipment.ExpectedArrivalAt:yyyy-MM-dd HH:mm} UTC, total recovery cost ${chosen.TotalCost:N2}. " +
                              "Carrier bookings must be confirmed by the dispatcher."
            });
        }
        else
        {
            rec.Status = RecommendationStatus.Rejected;
            db.ShipmentEvents.Add(new ShipmentEvent
            {
                OrganizationId = organizationId, ShipmentId = shipment.Id, EventType = "RecoveryRejected", OccurredAt = now, UserId = userId,
                Description = "Recovery recommendation rejected." + (string.IsNullOrWhiteSpace(comment) ? "" : $" Reason: {comment}")
            });
        }

        audit.Log(approve ? "RecoveryApproved" : "RecoveryRejected", nameof(RecoveryRecommendation), rec.Id.ToString(),
            new { scenarioId = rec.RecommendedScenarioId, comment, shipmentId = shipment.Id }, organizationId, userId);
        await db.SaveChangesAsync(ct);
        return rec;
    }

    private sealed record AllocationView(string OptionId, string Name, List<string> Modes, decimal Tons);
}
