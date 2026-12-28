using GrainRoute.Domain.Common;
using GrainRoute.Domain.Enums;

namespace GrainRoute.Domain.Entities;

public class Organization : BaseEntity
{
    public string Name { get; set; } = "";
    /// <summary>True for the seeded demonstration organization. Its data is simulated.</summary>
    public bool IsDemo { get; set; }
    public OrganizationSettings? Settings { get; set; }
}

public class User : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }
    public string Email { get; set; } = "";
    public string FullName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginAt { get; set; }
}

/// <summary>
/// Configurable business rules for one organization (cost assumptions, speeds, risk thresholds).
/// Kept in the database so they can be changed without a code deployment.
/// </summary>
public class OrganizationSettings : BaseEntity, ITenantOwned
{
    public Guid OrganizationId { get; set; }

    // Cost assumptions (USD)
    public decimal DelayPenaltyPerTonPerDay { get; set; } = 1.50m;
    public decimal StorageCostPerTonPerDay { get; set; } = 0.25m;
    public decimal TransshipmentCostPerTon { get; set; } = 4.00m;
    public decimal HandlingCostPerTon { get; set; } = 1.50m;

    // Transit-time assumptions
    public decimal BargeMilesPerDay { get; set; } = 110m;
    public decimal RailMilesPerDay { get; set; } = 300m;
    public decimal RailTerminalDwellDays { get; set; } = 2m;
    public decimal TruckMilesPerDay { get; set; } = 450m;
    public decimal TruckRoadCircuityFactor { get; set; } = 1.25m;
    public decimal TransloadDays { get; set; } = 1m;

    // Risk classification thresholds (risk score 0-100)
    public int RiskMediumThreshold { get; set; } = 35;
    public int RiskHighThreshold { get; set; } = 60;
    public int RiskCriticalThreshold { get; set; } = 80;

    /// <summary>When false the optimizer ignores capacity that a carrier has not confirmed.</summary>
    public bool AllowUnconfirmedCapacity { get; set; } = true;
}
