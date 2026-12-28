using GrainRoute.Domain.Common;
using GrainRoute.Domain.Enums;

namespace GrainRoute.Domain.Entities;

/// <summary>
/// A detected transportation disruption. OrganizationId is null for public-source data and set for
/// simulated disruptions, so one organization's simulation never shows up for another organization.
/// </summary>
public class Disruption : BaseEntity, IOptionallyTenantOwned
{
    public Guid? OrganizationId { get; set; }
    public DisruptionType Type { get; set; }
    public Severity Severity { get; set; }
    public DisruptionStatus Status { get; set; } = DisruptionStatus.Active;
    public string Title { get; set; } = "";
    public Guid? WaterwaySegmentId { get; set; }
    public WaterwaySegment? WaterwaySegment { get; set; }
    public Guid? LockId { get; set; }
    public WaterwayLock? Lock { get; set; }
    public Guid? TerminalId { get; set; }
    public Terminal? Terminal { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? ExpectedEndAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public decimal EstimatedDelayHours { get; set; }
    /// <summary>Share of normal barge load that cannot be carried (e.g. draft restriction), 0-100.</summary>
    public decimal CapacityReductionPct { get; set; }

    // Source information - never fabricated, always kept.
    public string Source { get; set; } = "";
    public bool IsSimulated { get; set; }
    public DateTime SourceTimestamp { get; set; }
    public string? SourceReference { get; set; }

    /// <summary>Code of the business rule that created this disruption, e.g. LOW_WATER_STAGE.</summary>
    public string RuleCode { get; set; } = "";
    /// <summary>Plain-language explanation of why the alert was generated.</summary>
    public string Explanation { get; set; } = "";

    public List<DisruptionAffectedShipment> AffectedShipments { get; set; } = new();
}

public class DisruptionAffectedShipment : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public Guid DisruptionId { get; set; }
    public Disruption? Disruption { get; set; }
    public Guid ShipmentId { get; set; }
    public Shipment? Shipment { get; set; }
    public decimal AffectedTons { get; set; }
    public decimal EstimatedDelayHours { get; set; }
    public string Explanation { get; set; } = "";
}

public class WaterLevelObservation : BaseEntity, IOptionallyTenantOwned
{
    public Guid WaterwaySegmentId { get; set; }
    public string GaugeName { get; set; } = "";
    public decimal StageFt { get; set; }
    public DateTime ObservedAt { get; set; }
    public string Source { get; set; } = "";
    public bool IsSimulated { get; set; }
    /// <summary>Set for simulated readings so they stay private to the organization that made them.</summary>
    public Guid? OrganizationId { get; set; }
}

public class WeatherObservation : BaseEntity, IOptionallyTenantOwned
{
    public Guid? WaterwaySegmentId { get; set; }
    public string Summary { get; set; } = "";
    public Severity Severity { get; set; }
    public DateTime ObservedAt { get; set; }
    public string Source { get; set; } = "";
    public bool IsSimulated { get; set; }
    public Guid? OrganizationId { get; set; }
}

public class TerminalCapacitySnapshot : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public Guid TerminalId { get; set; }
    public decimal UtilizationPct { get; set; }
    public decimal AvailableLoadingTonsPerDay { get; set; }
    public int QueueLength { get; set; }
    public DateTime ObservedAt { get; set; }
    public string Source { get; set; } = "";
    public bool IsSimulated { get; set; }
}

/// <summary>Health record for each external data provider (last attempt, last success).</summary>
public class DataSourceUpdate : BaseEntity
{
    public string ProviderName { get; set; } = "";
    public string DataType { get; set; } = "";
    public DataSourceStatus Status { get; set; } = DataSourceStatus.Never;
    public DateTime? LastAttemptAt { get; set; }
    public DateTime? LastSuccessAt { get; set; }
    public int RecordsReceived { get; set; }
    public string? Message { get; set; }
    public bool IsSimulated { get; set; }
}
