using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Application.Abstractions;

/// <summary>Database access used by the application layer. Implemented by the EF Core context.</summary>
public interface IAppDbContext
{
    DbSet<Organization> Organizations { get; }
    DbSet<OrganizationSettings> OrganizationSettings { get; }
    DbSet<User> Users { get; }
    DbSet<Customer> Customers { get; }
    DbSet<Commodity> Commodities { get; }
    DbSet<Shipment> Shipments { get; }
    DbSet<ShipmentRouteSegment> ShipmentRouteSegments { get; }
    DbSet<ShipmentEvent> ShipmentEvents { get; }
    DbSet<EquipmentUnit> EquipmentUnits { get; }
    DbSet<Waterway> Waterways { get; }
    DbSet<WaterwaySegment> WaterwaySegments { get; }
    DbSet<WaterwayLock> Locks { get; }
    DbSet<Terminal> Terminals { get; }
    DbSet<GrainFacility> GrainFacilities { get; }
    DbSet<RailCorridor> RailCorridors { get; }
    DbSet<Disruption> Disruptions { get; }
    DbSet<DisruptionAffectedShipment> DisruptionAffectedShipments { get; }
    DbSet<WaterLevelObservation> WaterLevelObservations { get; }
    DbSet<WeatherObservation> WeatherObservations { get; }
    DbSet<TerminalCapacitySnapshot> TerminalCapacitySnapshots { get; }
    DbSet<DataSourceUpdate> DataSourceUpdates { get; }
    DbSet<ShipmentRiskAssessment> ShipmentRiskAssessments { get; }
    DbSet<RecoveryRecommendation> RecoveryRecommendations { get; }
    DbSet<RecoveryScenario> RecoveryScenarios { get; }
    DbSet<TransportationRate> TransportationRates { get; }
    DbSet<CapacityOffer> CapacityOffers { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<AuditLog> AuditLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>The signed-in user, taken from the JWT. Empty values when no user (background jobs).</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid UserId { get; }
    Guid OrganizationId { get; }
    UserRole Role { get; }
    string? IpAddress { get; }
}

/// <summary>Clock abstraction so tests can control "now".</summary>
public interface IClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
