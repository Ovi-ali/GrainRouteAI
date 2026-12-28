using GrainRoute.Domain.Common;
using GrainRoute.Domain.Enums;
using NetTopologySuite.Geometries;

namespace GrainRoute.Domain.Entities;

/// <summary>Public reference data: a navigable river (e.g. Illinois River). Shared by all organizations.</summary>
public class Waterway : BaseEntity
{
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public List<WaterwaySegment> Segments { get; set; } = new();
}

/// <summary>
/// A stretch of a waterway between two network nodes. Segments form an undirected graph
/// (UpstreamNode - DownstreamNode) that the route planner searches.
/// </summary>
public class WaterwaySegment : BaseEntity
{
    public Guid WaterwayId { get; set; }
    public Waterway? Waterway { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string UpstreamNode { get; set; } = "";
    public string DownstreamNode { get; set; } = "";
    public decimal StartRiverMile { get; set; }
    public decimal EndRiverMile { get; set; }
    public decimal LengthMiles { get; set; }
    public NavigationStatus NavigationStatus { get; set; } = NavigationStatus.Open;
    public string? NavigationRestrictions { get; set; }

    /// <summary>Reference gauge used for water-level rules on this segment.</summary>
    public string? ReferenceGauge { get; set; }
    public decimal? CurrentStageFt { get; set; }
    public DateTime? StageObservedAt { get; set; }
    public bool StageIsSimulated { get; set; }

    // Water-level rule thresholds (feet on the reference gauge). Configurable per segment.
    public decimal? LowWaterStageFt { get; set; }
    public decimal? CriticalLowStageFt { get; set; }
    public decimal? FloodStageFt { get; set; }

    public LineString? Geometry { get; set; }
    public List<WaterwayLock> Locks { get; set; } = new();
}

public class WaterwayLock : BaseEntity
{
    public Guid WaterwaySegmentId { get; set; }
    public WaterwaySegment? WaterwaySegment { get; set; }
    public string Name { get; set; } = "";
    public decimal RiverMile { get; set; }
    public NavigationStatus Status { get; set; } = NavigationStatus.Open;
    public Point? Location { get; set; }
}

/// <summary>A terminal the organization uses (river terminal, rail terminal, export terminal ...).</summary>
public class Terminal : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public TerminalType Type { get; set; }
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public Point? Location { get; set; }
    public bool SupportsBarge { get; set; }
    public bool SupportsRail { get; set; }
    public bool SupportsTruck { get; set; }
    /// <summary>Waterway segment the terminal sits on (barge terminals only).</summary>
    public Guid? WaterwaySegmentId { get; set; }
    public WaterwaySegment? WaterwaySegment { get; set; }
    public decimal? RiverMile { get; set; }
    public decimal LoadingCapacityTonsPerDay { get; set; }
    public decimal UnloadingCapacityTonsPerDay { get; set; }
    public decimal StorageCapacityTons { get; set; }
    public decimal AvailableStorageTons { get; set; }
    public OperatingStatus OperatingStatus { get; set; } = OperatingStatus.Operational;
    public bool IsSimulated { get; set; }
}

public class GrainFacility : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public Point? Location { get; set; }
    public List<string> CommodityCodes { get; set; } = new();
    public decimal StorageCapacityTons { get; set; }
    public decimal AvailableCapacityTons { get; set; }
    public bool IsSimulated { get; set; }
}

public class RailCorridor : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = "";
    public string RailroadOperator { get; set; } = "";
    public Guid OriginTerminalId { get; set; }
    public Terminal? OriginTerminal { get; set; }
    public Guid DestinationTerminalId { get; set; }
    public Terminal? DestinationTerminal { get; set; }
    public decimal DistanceMiles { get; set; }
    public OperatingStatus ServiceStatus { get; set; } = OperatingStatus.Operational;
    public string? KnownRestrictions { get; set; }
    public bool IsSimulated { get; set; }
}
