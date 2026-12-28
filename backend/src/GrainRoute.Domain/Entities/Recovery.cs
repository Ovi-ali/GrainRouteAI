using GrainRoute.Domain.Common;
using GrainRoute.Domain.Enums;

namespace GrainRoute.Domain.Entities;

public class ShipmentRiskAssessment : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public Guid ShipmentId { get; set; }
    public int Score { get; set; }
    public RiskLevel Level { get; set; }
    public DateTime PredictedArrivalAt { get; set; }
    public decimal EstimatedDelayHours { get; set; }
    public string? AffectedSegment { get; set; }
    public string ConfidenceLevel { get; set; } = "Low";
    public string ConfidenceNote { get; set; } = "";
    /// <summary>JSON array of {name, points, detail} explaining the score.</summary>
    public string FactorsJson { get; set; } = "[]";
    public string ModelVersion { get; set; } = "";
    public DateTime AssessedAt { get; set; }
}

/// <summary>One recovery analysis run for a shipment. Holds the scenarios and the human decision.</summary>
public class RecoveryRecommendation : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public Guid ShipmentId { get; set; }
    public Shipment? Shipment { get; set; }
    public Guid? TriggerDisruptionId { get; set; }
    public RecommendationStatus Status { get; set; } = RecommendationStatus.PendingReview;
    public Guid? RecommendedScenarioId { get; set; }
    public string SolverStatus { get; set; } = "";
    public string Explanation { get; set; } = "";
    /// <summary>JSON copy of the assumptions used (rates, penalties, speeds) so the result is reproducible.</summary>
    public string InputsJson { get; set; } = "{}";
    public DateTime GeneratedAt { get; set; }
    public Guid? DecidedByUserId { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionComment { get; set; }
    public List<RecoveryScenario> Scenarios { get; set; } = new();
}

public class RecoveryScenario : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public Guid RecommendationId { get; set; }
    public string Name { get; set; } = "";
    public RecoveryOptionKind Kind { get; set; }
    public bool IsFeasible { get; set; }
    public string FeasibilityNotes { get; set; } = "";
    public decimal TransportCost { get; set; }
    public decimal TransshipmentCost { get; set; }
    public decimal HandlingCost { get; set; }
    public decimal StorageCost { get; set; }
    public decimal DelayPenalty { get; set; }
    public decimal TotalCost { get; set; }
    public decimal AdditionalCostVsOriginal { get; set; }
    public DateTime? ExpectedDeliveryAt { get; set; }
    public decimal EstimatedDelayHours { get; set; }
    public bool MeetsDeadline { get; set; }
    public bool CapacityConfirmed { get; set; }
    public decimal AvailableCapacityTons { get; set; }
    /// <summary>JSON array of {optionId, name, mode, tons, costPerTon, capacityConfirmed}.</summary>
    public string AllocationsJson { get; set; } = "[]";
    public string Explanation { get; set; } = "";
    public int Rank { get; set; }
}

/// <summary>Rate assumption per mode. Seeded values are demonstration values, NOT market rates.</summary>
public class TransportationRate : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public TransportMode Mode { get; set; }
    public string Description { get; set; } = "";
    public decimal RatePerTonMile { get; set; }
    public decimal FixedCostPerTon { get; set; }
    public string Source { get; set; } = "";
    public bool IsSimulated { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
}

/// <summary>
/// Available alternative capacity (rail cars, trucks, barge loading slots) offered by a carrier or terminal.
/// The recovery engine only uses capacity that is recorded here; it never invents availability.
/// </summary>
public class CapacityOffer : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public TransportMode Mode { get; set; }
    public string Description { get; set; } = "";
    public Guid? RailCorridorId { get; set; }
    public RailCorridor? RailCorridor { get; set; }
    /// <summary>For truck capacity: the terminal the trucks deliver to.</summary>
    public Guid? ToTerminalId { get; set; }
    public Terminal? ToTerminal { get; set; }
    /// <summary>For truck capacity: the terminal the trucks load at.</summary>
    public Guid? FromTerminalId { get; set; }
    public decimal AvailableTons { get; set; }
    public DateTime AvailableFrom { get; set; }
    public DateTime AvailableTo { get; set; }
    public bool IsConfirmed { get; set; }
    /// <summary>Empty list = all commodities accepted.</summary>
    public List<string> CommodityCodes { get; set; } = new();
    public decimal MinimumLotTons { get; set; }
    public string Source { get; set; } = "";
    public bool IsSimulated { get; set; }
}
