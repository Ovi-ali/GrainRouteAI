namespace GrainRoute.Domain.Enums;

/// <summary>The six fixed user roles. Each maps to an authorization policy in the API.</summary>
public enum UserRole
{
    SuperAdmin,
    OrganizationAdmin,
    LogisticsManager,
    Dispatcher,
    Analyst,
    ReadOnly
}

public enum TransportMode
{
    Barge,
    Rail,
    Truck,
    Multimodal
}

public enum ShipmentStatus
{
    Planned,
    Scheduled,
    InTransit,
    AtRisk,
    Delayed,
    RecoveryRequired,
    Delivered,
    Cancelled
}

public enum DeliveryCommitment
{
    /// <summary>Delivery deadline is contractual: late options are not allowed.</summary>
    Hard,
    /// <summary>Late delivery is allowed but costs a delay penalty.</summary>
    Flexible
}

public enum NavigationStatus
{
    Open,
    Restricted,
    Closed
}

public enum OperatingStatus
{
    Operational,
    Limited,
    Congested,
    Closed
}

public enum TerminalType
{
    CountryElevator,
    RiverTerminal,
    RailTerminal,
    ExportTerminal,
    Transload
}

public enum DisruptionType
{
    LowWater,
    HighWater,
    LockClosure,
    LockCongestion,
    TerminalCongestion,
    WeatherRisk
}

public enum Severity
{
    Low,
    Medium,
    High,
    Critical
}

public enum DisruptionStatus
{
    Active,
    Resolved
}

public enum RiskLevel
{
    Low,
    Medium,
    High,
    Critical
}

public enum RecommendationStatus
{
    PendingReview,
    Approved,
    Rejected,
    NoFeasibleOption,
    Superseded
}

public enum RecoveryOptionKind
{
    ContinueOriginal,
    DelayDeparture,
    RailDiversion,
    AlternateTerminal,
    TruckDirect,
    OptimizedMix
}

public enum EquipmentType
{
    Vessel,
    Barge,
    Railcar,
    Truck
}

public enum DataSourceStatus
{
    Never,
    Success,
    Failed,
    Disabled
}
