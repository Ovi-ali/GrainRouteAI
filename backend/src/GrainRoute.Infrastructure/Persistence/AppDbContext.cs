using GrainRoute.Application.Abstractions;
using GrainRoute.Domain.Common;
using GrainRoute.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Infrastructure.Persistence;

/// <summary>
/// EF Core context for PostgreSQL + PostGIS.
/// Organization isolation: every ITenantOwned entity gets a global query filter on the signed-in user's
/// organization. With no signed-in user the filter matches nothing (safe default); background jobs must
/// call IgnoreQueryFilters() and filter by organization explicitly.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser currentUser)
    : DbContext(options), IAppDbContext
{
    /// <summary>Read by the query filters each time a query runs.</summary>
    public Guid CurrentOrganizationId => currentUser.IsAuthenticated ? currentUser.OrganizationId : Guid.Empty;

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationSettings> OrganizationSettings => Set<OrganizationSettings>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Commodity> Commodities => Set<Commodity>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ShipmentRouteSegment> ShipmentRouteSegments => Set<ShipmentRouteSegment>();
    public DbSet<ShipmentEvent> ShipmentEvents => Set<ShipmentEvent>();
    public DbSet<EquipmentUnit> EquipmentUnits => Set<EquipmentUnit>();
    public DbSet<Waterway> Waterways => Set<Waterway>();
    public DbSet<WaterwaySegment> WaterwaySegments => Set<WaterwaySegment>();
    public DbSet<WaterwayLock> Locks => Set<WaterwayLock>();
    public DbSet<Terminal> Terminals => Set<Terminal>();
    public DbSet<GrainFacility> GrainFacilities => Set<GrainFacility>();
    public DbSet<RailCorridor> RailCorridors => Set<RailCorridor>();
    public DbSet<Disruption> Disruptions => Set<Disruption>();
    public DbSet<DisruptionAffectedShipment> DisruptionAffectedShipments => Set<DisruptionAffectedShipment>();
    public DbSet<WaterLevelObservation> WaterLevelObservations => Set<WaterLevelObservation>();
    public DbSet<WeatherObservation> WeatherObservations => Set<WeatherObservation>();
    public DbSet<TerminalCapacitySnapshot> TerminalCapacitySnapshots => Set<TerminalCapacitySnapshot>();
    public DbSet<DataSourceUpdate> DataSourceUpdates => Set<DataSourceUpdate>();
    public DbSet<ShipmentRiskAssessment> ShipmentRiskAssessments => Set<ShipmentRiskAssessment>();
    public DbSet<RecoveryRecommendation> RecoveryRecommendations => Set<RecoveryRecommendation>();
    public DbSet<RecoveryScenario> RecoveryScenarios => Set<RecoveryScenario>();
    public DbSet<TransportationRate> TransportationRates => Set<TransportationRate>();
    public DbSet<CapacityOffer> CapacityOffers => Set<CapacityOffer>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        // Money and quantities: exact decimal math, never floating point.
        c.Properties<decimal>().HavePrecision(18, 4);
        // Enums stored as readable text.
        c.Properties<Domain.Enums.UserRole>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.TransportMode>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.ShipmentStatus>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.DeliveryCommitment>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.NavigationStatus>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.OperatingStatus>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.TerminalType>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.DisruptionType>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.Severity>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.DisruptionStatus>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.RiskLevel>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.RecommendationStatus>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.RecoveryOptionKind>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.EquipmentType>().HaveConversion<string>().HaveMaxLength(40);
        c.Properties<Domain.Enums.DataSourceStatus>().HaveConversion<string>().HaveMaxLength(40);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasPostgresExtension("postgis");
        b.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Organization-level data isolation.
        b.Entity<User>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<OrganizationSettings>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<Customer>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<Shipment>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<ShipmentEvent>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<EquipmentUnit>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<Terminal>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<GrainFacility>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<RailCorridor>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<DisruptionAffectedShipment>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<TerminalCapacitySnapshot>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<ShipmentRiskAssessment>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<RecoveryRecommendation>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<RecoveryScenario>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<TransportationRate>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<CapacityOffer>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<Notification>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        b.Entity<Organization>().HasQueryFilter(e => e.Id == CurrentOrganizationId);
        // Public rows (null organization) are visible to everyone; private rows only to their organization.
        b.Entity<Disruption>().HasQueryFilter(e => e.OrganizationId == null || e.OrganizationId == CurrentOrganizationId);
        b.Entity<WaterLevelObservation>().HasQueryFilter(e => e.OrganizationId == null || e.OrganizationId == CurrentOrganizationId);
        b.Entity<WeatherObservation>().HasQueryFilter(e => e.OrganizationId == null || e.OrganizationId == CurrentOrganizationId);
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        foreach (var e in ChangeTracker.Entries<BaseEntity>())
        {
            if (e.State == EntityState.Added)
            {
                e.Entity.CreatedAt = now;
                e.Entity.UpdatedAt = now;
            }
            else if (e.State == EntityState.Modified)
            {
                e.Entity.UpdatedAt = now;
            }
        }
        return base.SaveChangesAsync(ct);
    }
}
