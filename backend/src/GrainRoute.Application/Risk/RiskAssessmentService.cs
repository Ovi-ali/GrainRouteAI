using System.Text.Json;
using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Common;
using GrainRoute.Application.Disruptions;
using GrainRoute.Application.Notifications;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using GrainRoute.Prediction;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Application.Risk;

public sealed class RiskAssessmentService(IAppDbContext db, IRiskModel model, NotificationService notifications, IClock clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly ShipmentStatus[] Open =
    {
        ShipmentStatus.Planned, ShipmentStatus.Scheduled, ShipmentStatus.InTransit, ShipmentStatus.AtRisk,
        ShipmentStatus.Delayed, ShipmentStatus.RecoveryRequired
    };

    /// <summary>Active disruptions linked to the shipment (only those visible to its organization).</summary>
    public async Task<List<Disruption>> ActiveDisruptionsForAsync(Guid organizationId, Guid shipmentId, CancellationToken ct) =>
        await db.Disruptions.IgnoreQueryFilters()
            .Include(d => d.WaterwaySegment).Include(d => d.Lock).Include(d => d.Terminal)
            .Where(d => d.Status == DisruptionStatus.Active
                        && (d.OrganizationId == null || d.OrganizationId == organizationId)
                        && d.AffectedShipments.Any(a => a.ShipmentId == shipmentId && a.OrganizationId == organizationId))
            .OrderBy(d => d.StartedAt)
            .ToListAsync(ct);

    /// <summary>Scores the shipment, stores the assessment, updates status, and notifies on High/Critical. Caller saves.</summary>
    public async Task<ShipmentRiskAssessment> AssessAsync(Guid organizationId, Guid shipmentId, CancellationToken ct)
    {
        var shipment = await db.Shipments.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.Id == shipmentId && s.OrganizationId == organizationId, ct)
            ?? throw new NotFoundException("Shipment", shipmentId);
        var settings = await db.OrganizationSettings.IgnoreQueryFilters()
            .FirstAsync(x => x.OrganizationId == organizationId, ct);
        var disruptions = await ActiveDisruptionsForAsync(organizationId, shipmentId, ct);
        var start = DelayCalculator.ShipmentStart(shipment, clock.UtcNow);

        var input = new RiskInput(shipment.Id, shipment.Mode.ToString(), shipment.Status.ToString(), shipment.QuantityTons,
            shipment.PlannedDepartureAt, shipment.ExpectedArrivalAt, shipment.DeliveryDeadline,
            shipment.Commitment == DeliveryCommitment.Hard,
            disruptions.Select(d => new RiskDisruptionInput(d.Id, d.Type.ToString(), d.Severity.ToString(), d.Title,
                d.WaterwaySegment?.Name ?? d.Terminal?.Name, DelayCalculator.EffectiveDelayHours(d, start), d.CapacityReductionPct)).ToList(),
            new RiskThresholds(settings.RiskMediumThreshold, settings.RiskHighThreshold, settings.RiskCriticalThreshold));

        var result = model.Assess(input);
        var level = Enum.Parse<RiskLevel>(result.Level);
        var assessment = new ShipmentRiskAssessment
        {
            OrganizationId = organizationId, ShipmentId = shipment.Id, Score = result.Score, Level = level,
            PredictedArrivalAt = result.PredictedArrivalAt, EstimatedDelayHours = result.EstimatedDelayHours,
            AffectedSegment = result.AffectedSegment, ConfidenceLevel = result.ConfidenceLevel,
            ConfidenceNote = result.ConfidenceNote, FactorsJson = JsonSerializer.Serialize(result.Factors, Json),
            ModelVersion = result.ModelVersion, AssessedAt = clock.UtcNow
        };
        db.ShipmentRiskAssessments.Add(assessment);

        var previousLevel = shipment.CurrentRiskLevel;
        shipment.CurrentRiskScore = result.Score;
        shipment.CurrentRiskLevel = level;

        if (Open.Contains(shipment.Status))
        {
            var oldStatus = shipment.Status;
            var missesDeadline = result.PredictedArrivalAt > shipment.DeliveryDeadline;
            if (missesDeadline)
                shipment.Status = shipment.Status == ShipmentStatus.InTransit ? ShipmentStatus.Delayed : ShipmentStatus.RecoveryRequired;
            else if (level >= RiskLevel.Medium && shipment.Status != ShipmentStatus.InTransit)
                shipment.Status = ShipmentStatus.AtRisk;
            else if (level == RiskLevel.Low && disruptions.Count == 0 &&
                     shipment.Status is ShipmentStatus.AtRisk or ShipmentStatus.RecoveryRequired)
                shipment.Status = ShipmentStatus.Scheduled;

            if (oldStatus != shipment.Status)
                db.ShipmentEvents.Add(new ShipmentEvent
                {
                    OrganizationId = organizationId, ShipmentId = shipment.Id, EventType = "StatusChanged",
                    OccurredAt = clock.UtcNow,
                    Description = $"Status {oldStatus} -> {shipment.Status} after risk assessment (score {result.Score}, {result.Level})."
                });
        }

        if (level >= RiskLevel.High && previousLevel != level)
        {
            await notifications.NotifyAsync(organizationId, "HighRiskShipment",
                level == RiskLevel.Critical ? Severity.Critical : Severity.High,
                $"{shipment.ReferenceNumber} is {result.Level} risk",
                $"Risk score {result.Score}. Predicted arrival {result.PredictedArrivalAt:yyyy-MM-dd HH:mm} UTC " +
                $"vs deadline {shipment.DeliveryDeadline:yyyy-MM-dd HH:mm} UTC.",
                $"/shipments/{shipment.Id}", ct);
        }
        return assessment;
    }
}
