using System.ComponentModel.DataAnnotations;
using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Common;
using GrainRoute.Application.Disruptions;
using GrainRoute.Application.Network;
using GrainRoute.Application.Notifications;
using GrainRoute.Application.Recovery;
using GrainRoute.Application.Risk;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Application.Shipments;

public sealed class CreateShipmentRequest
{
    [Required] public Guid CustomerId { get; set; }
    [Required] public int CommodityId { get; set; }
    [Range(0.001, 1_000_000)] public decimal QuantityTons { get; set; }
    [Required] public Guid OriginTerminalId { get; set; }
    [Required] public Guid DestinationTerminalId { get; set; }
    public TransportMode Mode { get; set; } = TransportMode.Barge;
    public DateTime PlannedDepartureAt { get; set; }
    public DateTime ExpectedArrivalAt { get; set; }
    public DateTime DeliveryDeadline { get; set; }
    public DeliveryCommitment Commitment { get; set; } = DeliveryCommitment.Flexible;
    [MaxLength(1000)] public string? CommitmentNotes { get; set; }
    [Range(0, 100_000_000)] public decimal TransportationCost { get; set; }
    [MaxLength(200)] public string? EquipmentReference { get; set; }
    public ShipmentStatus Status { get; set; } = ShipmentStatus.Planned;
}

public sealed class UpdateShipmentStatusRequest
{
    public ShipmentStatus Status { get; set; }
    public DateTime? ActualArrivalAt { get; set; }
    [MaxLength(500)] public string? Note { get; set; }
}

public sealed class ShipmentService(
    IAppDbContext db, RiskAssessmentService risk, RecoveryService recovery, AuditService audit, IClock clock)
{
    private static readonly ShipmentStatus[] AllowedOnCreate = { ShipmentStatus.Planned, ShipmentStatus.Scheduled, ShipmentStatus.InTransit };

    public async Task<Shipment> CreateAsync(Guid organizationId, Guid userId, CreateShipmentRequest r, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        void Err(string f, string m) => errors[f] = new[] { m };

        if (r.QuantityTons <= 0) Err(nameof(r.QuantityTons), "Quantity must be greater than zero.");
        if (r.OriginTerminalId == r.DestinationTerminalId) Err(nameof(r.DestinationTerminalId), "Destination must differ from origin.");
        if (r.ExpectedArrivalAt <= r.PlannedDepartureAt) Err(nameof(r.ExpectedArrivalAt), "Expected arrival must be after planned departure.");
        if (r.DeliveryDeadline <= r.PlannedDepartureAt) Err(nameof(r.DeliveryDeadline), "Delivery deadline must be after planned departure.");
        if (!AllowedOnCreate.Contains(r.Status)) Err(nameof(r.Status), "New shipments must be Planned, Scheduled or In Transit.");

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == r.CustomerId, ct);
        if (customer is null) Err(nameof(r.CustomerId), "Customer not found.");
        var commodity = await db.Commodities.FirstOrDefaultAsync(c => c.Id == r.CommodityId, ct);
        if (commodity is null) Err(nameof(r.CommodityId), "Commodity not found.");
        var origin = await db.Terminals.FirstOrDefaultAsync(t => t.Id == r.OriginTerminalId, ct);
        if (origin is null) Err(nameof(r.OriginTerminalId), "Origin terminal not found.");
        var dest = await db.Terminals.FirstOrDefaultAsync(t => t.Id == r.DestinationTerminalId, ct);
        if (dest is null) Err(nameof(r.DestinationTerminalId), "Destination terminal not found.");
        if (errors.Count > 0) throw new RequestValidationException(errors);

        var settings = await db.OrganizationSettings.FirstAsync(ct);
        var route = new List<WaterwaySegment>();
        decimal distance;
        switch (r.Mode)
        {
            case TransportMode.Barge:
                if (!origin!.SupportsBarge || origin.WaterwaySegmentId is null)
                    throw RequestValidationException.Single(nameof(r.OriginTerminalId), $"{origin.Name} has no barge loading on a waterway.");
                if (!dest!.SupportsBarge || dest.WaterwaySegmentId is null)
                    throw RequestValidationException.Single(nameof(r.DestinationTerminalId), $"{dest.Name} has no barge unloading on a waterway.");
                var segments = await db.WaterwaySegments.ToListAsync(ct);
                route = RoutePlanner.FindRoute(segments, origin.WaterwaySegmentId.Value, dest.WaterwaySegmentId.Value)?.ToList()
                    ?? throw RequestValidationException.Single(nameof(r.DestinationTerminalId), "No barge route connects these terminals.");
                distance = RoutePlanner.DistanceMiles(route);
                break;
            case TransportMode.Rail:
                var corridor = await db.RailCorridors.FirstOrDefaultAsync(c => c.OriginTerminalId == origin!.Id && c.DestinationTerminalId == dest!.Id, ct);
                distance = corridor?.DistanceMiles ?? GeoMath.RoadMiles(origin!, dest!, 1.1m);
                break;
            default:
                distance = GeoMath.RoadMiles(origin!, dest!, settings.TruckRoadCircuityFactor);
                break;
        }

        var year = clock.UtcNow.Year;
        var count = await db.Shipments.CountAsync(s => s.ReferenceNumber.StartsWith($"GR-{year}-"), ct);
        var shipment = new Shipment
        {
            OrganizationId = organizationId, ReferenceNumber = $"GR-{year}-{count + 1:0000}",
            CustomerId = customer!.Id, CommodityId = commodity!.Id, QuantityTons = r.QuantityTons,
            OriginTerminalId = origin!.Id, DestinationTerminalId = dest!.Id, Mode = r.Mode,
            PlannedDepartureAt = DateTime.SpecifyKind(r.PlannedDepartureAt, DateTimeKind.Utc),
            ExpectedArrivalAt = DateTime.SpecifyKind(r.ExpectedArrivalAt, DateTimeKind.Utc),
            DeliveryDeadline = DateTime.SpecifyKind(r.DeliveryDeadline, DateTimeKind.Utc),
            Commitment = r.Commitment, CommitmentNotes = r.CommitmentNotes, TransportationCost = r.TransportationCost,
            EquipmentReference = r.EquipmentReference, Status = r.Status, RouteDistanceMiles = Math.Round(distance, 1)
        };
        for (var i = 0; i < route.Count; i++)
            shipment.RouteSegments.Add(new ShipmentRouteSegment { ShipmentId = shipment.Id, WaterwaySegmentId = route[i].Id, Sequence = i + 1 });
        db.Shipments.Add(shipment);
        db.ShipmentEvents.Add(new ShipmentEvent
        {
            OrganizationId = organizationId, ShipmentId = shipment.Id, EventType = "Created", OccurredAt = clock.UtcNow, UserId = userId,
            Description = $"Shipment created: {r.QuantityTons:N0} t {commodity.Name}, {origin.Name} -> {dest.Name} by {r.Mode}" +
                          (route.Count > 0 ? $" via {string.Join(", ", route.Select(x => x.Code))} (~{distance:0} river miles)." : ".")
        });
        audit.Log("ShipmentCreated", nameof(Shipment), shipment.Id.ToString(), new { shipment.ReferenceNumber, r.QuantityTons, r.Mode });
        await db.SaveChangesAsync(ct);

        await LinkExistingDisruptionsAsync(shipment, origin, dest, ct);
        return shipment;
    }

    /// <summary>A new shipment may already be on a disrupted route: link it, score it, and plan recovery if needed.</summary>
    private async Task LinkExistingDisruptionsAsync(Shipment s, Terminal origin, Terminal dest, CancellationToken ct)
    {
        var active = await db.Disruptions.Include(d => d.Lock).Include(d => d.WaterwaySegment).Include(d => d.Terminal)
            .Where(d => d.Status == DisruptionStatus.Active).ToListAsync(ct);
        var routeIds = s.RouteSegments.Select(r => r.WaterwaySegmentId).ToList();
        var hits = active.Where(d => RouteImpact.AffectsRoute(d, routeIds, origin, dest)).ToList();
        foreach (var d in hits)
            db.DisruptionAffectedShipments.Add(new DisruptionAffectedShipment
            {
                OrganizationId = s.OrganizationId, DisruptionId = d.Id, ShipmentId = s.Id, AffectedTons = s.QuantityTons,
                EstimatedDelayHours = DelayCalculator.EffectiveDelayHours(d, DelayCalculator.ShipmentStart(s, clock.UtcNow)),
                Explanation = $"Created on a route already affected by: {d.Title}."
            });
        await db.SaveChangesAsync(ct);

        var assessment = await risk.AssessAsync(s.OrganizationId, s.Id, ct);
        await db.SaveChangesAsync(ct);
        if (hits.Count > 0 && (assessment.Level >= RiskLevel.High || assessment.PredictedArrivalAt > s.DeliveryDeadline))
            await recovery.GenerateAsync(s.OrganizationId, s.Id, hits[0].Id, ct);
    }

    public async Task<Shipment> UpdateStatusAsync(Guid shipmentId, Guid userId, UpdateShipmentStatusRequest r, CancellationToken ct)
    {
        var s = await db.Shipments.FirstOrDefaultAsync(x => x.Id == shipmentId, ct) ?? throw new NotFoundException("Shipment", shipmentId);
        if (s.Status is ShipmentStatus.Delivered or ShipmentStatus.Cancelled)
            throw new BusinessRuleException($"Shipment is already {s.Status}.");
        if (r.Status == ShipmentStatus.Delivered)
        {
            if (r.ActualArrivalAt is null)
                throw RequestValidationException.Single(nameof(r.ActualArrivalAt), "Actual arrival is required when marking Delivered.");
            s.ActualArrivalAt = DateTime.SpecifyKind(r.ActualArrivalAt.Value, DateTimeKind.Utc);
        }
        var old = s.Status;
        s.Status = r.Status;
        db.ShipmentEvents.Add(new ShipmentEvent
        {
            OrganizationId = s.OrganizationId, ShipmentId = s.Id, EventType = "StatusChanged", OccurredAt = clock.UtcNow, UserId = userId,
            Description = $"Status {old} -> {r.Status} (manual)." + (string.IsNullOrWhiteSpace(r.Note) ? "" : $" {r.Note}")
        });
        audit.Log("ShipmentStatusChanged", nameof(Shipment), s.Id.ToString(), new { old, r.Status, r.Note });
        await db.SaveChangesAsync(ct);
        return s;
    }
}
