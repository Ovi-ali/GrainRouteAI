using GrainRoute.Domain.Common;
using GrainRoute.Domain.Enums;

namespace GrainRoute.Domain.Entities;

public class Customer : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = "";
    public string? ContactEmail { get; set; }
    public string? Notes { get; set; }
}

/// <summary>Lookup table: Corn, Soybeans, Wheat, Sorghum.</summary>
public class Commodity
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

public class Shipment : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public string ReferenceNumber { get; set; } = "";
    public Guid CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int CommodityId { get; set; }
    public Commodity? Commodity { get; set; }
    public decimal QuantityTons { get; set; }
    public Guid OriginTerminalId { get; set; }
    public Terminal? OriginTerminal { get; set; }
    public Guid DestinationTerminalId { get; set; }
    public Terminal? DestinationTerminal { get; set; }
    public TransportMode Mode { get; set; }
    public DateTime PlannedDepartureAt { get; set; }
    public DateTime ExpectedArrivalAt { get; set; }
    public DateTime? ActualArrivalAt { get; set; }
    public DateTime DeliveryDeadline { get; set; }
    public DeliveryCommitment Commitment { get; set; } = DeliveryCommitment.Flexible;
    public string? CommitmentNotes { get; set; }
    /// <summary>Total planned transportation cost (USD) for the whole shipment.</summary>
    public decimal TransportationCost { get; set; }
    public ShipmentStatus Status { get; set; } = ShipmentStatus.Planned;
    /// <summary>Vessel / barge / railcar / truck reference (free text).</summary>
    public string? EquipmentReference { get; set; }
    public decimal RouteDistanceMiles { get; set; }

    public int? CurrentRiskScore { get; set; }
    public RiskLevel? CurrentRiskLevel { get; set; }

    public List<ShipmentRouteSegment> RouteSegments { get; set; } = new();
    public List<ShipmentEvent> Events { get; set; } = new();
}

/// <summary>Ordered list of waterway segments a barge shipment passes through.</summary>
public class ShipmentRouteSegment
{
    public Guid ShipmentId { get; set; }
    public Guid WaterwaySegmentId { get; set; }
    public WaterwaySegment? WaterwaySegment { get; set; }
    public int Sequence { get; set; }
}

public class ShipmentEvent : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public Guid ShipmentId { get; set; }
    public string EventType { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTime OccurredAt { get; set; }
    public Guid? UserId { get; set; }
}

/// <summary>Vessels, barges, railcars and trucks (one table, typed).</summary>
public class EquipmentUnit : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public EquipmentType Type { get; set; }
    public string Reference { get; set; } = "";
    public decimal CapacityTons { get; set; }
    public string? Operator { get; set; }
    public string? Notes { get; set; }
}
