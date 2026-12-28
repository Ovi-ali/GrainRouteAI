using GrainRoute.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GrainRoute.Infrastructure.Persistence;

// Keys, relationships, column types and indexes. Spatial columns use WGS84 (SRID 4326).

internal sealed class OrganizationConfig : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> e)
    {
        e.Property(x => x.Name).HasMaxLength(200).IsRequired();
        e.HasOne(x => x.Settings).WithOne().HasForeignKey<OrganizationSettings>(s => s.OrganizationId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class OrganizationSettingsConfig : IEntityTypeConfiguration<OrganizationSettings>
{
    public void Configure(EntityTypeBuilder<OrganizationSettings> e) => e.HasIndex(x => x.OrganizationId).IsUnique();
}

internal sealed class UserConfig : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> e)
    {
        e.Property(x => x.Email).HasMaxLength(256).IsRequired();
        e.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        e.Property(x => x.PasswordHash).IsRequired();
        e.HasIndex(x => x.Email).IsUnique();
        e.HasIndex(x => x.OrganizationId);
        e.HasOne(x => x.Organization).WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CustomerConfig : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> e)
    {
        e.Property(x => x.Name).HasMaxLength(200).IsRequired();
        e.HasIndex(x => new { x.OrganizationId, x.Name });
        e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CommodityConfig : IEntityTypeConfiguration<Commodity>
{
    public void Configure(EntityTypeBuilder<Commodity> e)
    {
        e.Property(x => x.Id).ValueGeneratedNever();
        e.Property(x => x.Code).HasMaxLength(20).IsRequired();
        e.HasIndex(x => x.Code).IsUnique();
        e.HasData(
            new Commodity { Id = 1, Code = "CORN", Name = "Corn" },
            new Commodity { Id = 2, Code = "SOYBEANS", Name = "Soybeans" },
            new Commodity { Id = 3, Code = "WHEAT", Name = "Wheat" },
            new Commodity { Id = 4, Code = "SORGHUM", Name = "Sorghum" });
    }
}

internal sealed class ShipmentConfig : IEntityTypeConfiguration<Shipment>
{
    public void Configure(EntityTypeBuilder<Shipment> e)
    {
        e.Property(x => x.ReferenceNumber).HasMaxLength(40).IsRequired();
        e.Property(x => x.QuantityTons).HasPrecision(14, 3);
        e.Property(x => x.TransportationCost).HasPrecision(16, 2);
        e.HasIndex(x => new { x.OrganizationId, x.ReferenceNumber }).IsUnique();
        e.HasIndex(x => new { x.OrganizationId, x.Status });
        e.HasIndex(x => new { x.OrganizationId, x.DeliveryDeadline });
        e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Commodity).WithMany().HasForeignKey(x => x.CommodityId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.OriginTerminal).WithMany().HasForeignKey(x => x.OriginTerminalId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.DestinationTerminal).WithMany().HasForeignKey(x => x.DestinationTerminalId).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.RouteSegments).WithOne().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.Events).WithOne().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ShipmentRouteSegmentConfig : IEntityTypeConfiguration<ShipmentRouteSegment>
{
    public void Configure(EntityTypeBuilder<ShipmentRouteSegment> e)
    {
        e.HasKey(x => new { x.ShipmentId, x.Sequence });
        e.HasIndex(x => x.WaterwaySegmentId);
        e.HasOne(x => x.WaterwaySegment).WithMany().HasForeignKey(x => x.WaterwaySegmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ShipmentEventConfig : IEntityTypeConfiguration<ShipmentEvent>
{
    public void Configure(EntityTypeBuilder<ShipmentEvent> e)
    {
        e.Property(x => x.EventType).HasMaxLength(60);
        e.HasIndex(x => new { x.ShipmentId, x.OccurredAt });
    }
}

internal sealed class EquipmentUnitConfig : IEntityTypeConfiguration<EquipmentUnit>
{
    public void Configure(EntityTypeBuilder<EquipmentUnit> e)
    {
        e.Property(x => x.Reference).HasMaxLength(100).IsRequired();
        e.HasIndex(x => new { x.OrganizationId, x.Type, x.Reference }).IsUnique();
    }
}

internal sealed class WaterwayConfig : IEntityTypeConfiguration<Waterway>
{
    public void Configure(EntityTypeBuilder<Waterway> e)
    {
        e.Property(x => x.Code).HasMaxLength(20);
        e.HasIndex(x => x.Code).IsUnique();
        e.HasMany(x => x.Segments).WithOne(s => s.Waterway).HasForeignKey(s => s.WaterwayId);
    }
}

internal sealed class WaterwaySegmentConfig : IEntityTypeConfiguration<WaterwaySegment>
{
    public void Configure(EntityTypeBuilder<WaterwaySegment> e)
    {
        e.Property(x => x.Code).HasMaxLength(20);
        e.HasIndex(x => x.Code).IsUnique();
        e.Property(x => x.Geometry).HasColumnType("geometry(LineString,4326)");
        e.HasIndex(x => x.Geometry).HasMethod("gist");
        e.HasMany(x => x.Locks).WithOne(l => l.WaterwaySegment).HasForeignKey(l => l.WaterwaySegmentId);
    }
}

internal sealed class LockConfig : IEntityTypeConfiguration<WaterwayLock>
{
    public void Configure(EntityTypeBuilder<WaterwayLock> e)
    {
        e.Property(x => x.Location).HasColumnType("geometry(Point,4326)");
        e.HasIndex(x => x.Location).HasMethod("gist");
    }
}

internal sealed class TerminalConfig : IEntityTypeConfiguration<Terminal>
{
    public void Configure(EntityTypeBuilder<Terminal> e)
    {
        e.Property(x => x.Name).HasMaxLength(200).IsRequired();
        e.Property(x => x.Code).HasMaxLength(40);
        e.Property(x => x.Location).HasColumnType("geometry(Point,4326)");
        e.HasIndex(x => x.Location).HasMethod("gist");
        e.HasIndex(x => new { x.OrganizationId, x.Code }).IsUnique();
        e.HasOne(x => x.WaterwaySegment).WithMany().HasForeignKey(x => x.WaterwaySegmentId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class GrainFacilityConfig : IEntityTypeConfiguration<GrainFacility>
{
    public void Configure(EntityTypeBuilder<GrainFacility> e)
    {
        e.Property(x => x.Location).HasColumnType("geometry(Point,4326)");
        e.HasIndex(x => x.OrganizationId);
    }
}

internal sealed class RailCorridorConfig : IEntityTypeConfiguration<RailCorridor>
{
    public void Configure(EntityTypeBuilder<RailCorridor> e)
    {
        e.HasOne(x => x.OriginTerminal).WithMany().HasForeignKey(x => x.OriginTerminalId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.DestinationTerminal).WithMany().HasForeignKey(x => x.DestinationTerminalId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.OrganizationId, x.OriginTerminalId, x.DestinationTerminalId });
    }
}

internal sealed class DisruptionConfig : IEntityTypeConfiguration<Disruption>
{
    public void Configure(EntityTypeBuilder<Disruption> e)
    {
        e.Property(x => x.Title).HasMaxLength(300);
        e.Property(x => x.RuleCode).HasMaxLength(60);
        e.HasIndex(x => new { x.Status, x.Type });
        e.HasIndex(x => x.OrganizationId);
        e.HasOne(x => x.WaterwaySegment).WithMany().HasForeignKey(x => x.WaterwaySegmentId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Lock).WithMany().HasForeignKey(x => x.LockId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Terminal).WithMany().HasForeignKey(x => x.TerminalId).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.AffectedShipments).WithOne(a => a.Disruption).HasForeignKey(a => a.DisruptionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class DisruptionAffectedShipmentConfig : IEntityTypeConfiguration<DisruptionAffectedShipment>
{
    public void Configure(EntityTypeBuilder<DisruptionAffectedShipment> e)
    {
        e.HasIndex(x => new { x.DisruptionId, x.ShipmentId }).IsUnique();
        e.HasIndex(x => x.ShipmentId);
        e.HasOne(x => x.Shipment).WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WaterLevelObservationConfig : IEntityTypeConfiguration<WaterLevelObservation>
{
    public void Configure(EntityTypeBuilder<WaterLevelObservation> e)
    {
        e.HasIndex(x => new { x.WaterwaySegmentId, x.ObservedAt });
        e.HasOne<WaterwaySegment>().WithMany().HasForeignKey(x => x.WaterwaySegmentId);
    }
}

internal sealed class TerminalCapacitySnapshotConfig : IEntityTypeConfiguration<TerminalCapacitySnapshot>
{
    public void Configure(EntityTypeBuilder<TerminalCapacitySnapshot> e)
    {
        e.HasIndex(x => new { x.TerminalId, x.ObservedAt });
        e.HasOne<Terminal>().WithMany().HasForeignKey(x => x.TerminalId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class DataSourceUpdateConfig : IEntityTypeConfiguration<DataSourceUpdate>
{
    public void Configure(EntityTypeBuilder<DataSourceUpdate> e) => e.HasIndex(x => new { x.ProviderName, x.DataType }).IsUnique();
}

internal sealed class RiskAssessmentConfig : IEntityTypeConfiguration<ShipmentRiskAssessment>
{
    public void Configure(EntityTypeBuilder<ShipmentRiskAssessment> e)
    {
        e.Property(x => x.FactorsJson).HasColumnType("jsonb");
        e.HasIndex(x => new { x.ShipmentId, x.AssessedAt });
        e.HasOne<Shipment>().WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RecoveryRecommendationConfig : IEntityTypeConfiguration<RecoveryRecommendation>
{
    public void Configure(EntityTypeBuilder<RecoveryRecommendation> e)
    {
        e.Property(x => x.InputsJson).HasColumnType("jsonb");
        e.HasIndex(x => new { x.OrganizationId, x.Status });
        e.HasIndex(x => x.ShipmentId);
        e.HasOne(x => x.Shipment).WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.Scenarios).WithOne().HasForeignKey(s => s.RecommendationId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RecoveryScenarioConfig : IEntityTypeConfiguration<RecoveryScenario>
{
    public void Configure(EntityTypeBuilder<RecoveryScenario> e)
    {
        e.Property(x => x.AllocationsJson).HasColumnType("jsonb");
        foreach (var p in new[] { nameof(RecoveryScenario.TransportCost), nameof(RecoveryScenario.TransshipmentCost),
                     nameof(RecoveryScenario.HandlingCost), nameof(RecoveryScenario.StorageCost), nameof(RecoveryScenario.DelayPenalty),
                     nameof(RecoveryScenario.TotalCost), nameof(RecoveryScenario.AdditionalCostVsOriginal) })
            e.Property<decimal>(p).HasPrecision(16, 2);
    }
}

internal sealed class CapacityOfferConfig : IEntityTypeConfiguration<CapacityOffer>
{
    public void Configure(EntityTypeBuilder<CapacityOffer> e)
    {
        e.HasIndex(x => new { x.OrganizationId, x.Mode });
        e.HasOne(x => x.RailCorridor).WithMany().HasForeignKey(x => x.RailCorridorId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.ToTerminal).WithMany().HasForeignKey(x => x.ToTerminalId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<Terminal>().WithMany().HasForeignKey(x => x.FromTerminalId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class NotificationConfig : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> e)
    {
        e.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt });
        e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AuditLogConfig : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> e)
    {
        e.Property(x => x.DetailsJson).HasColumnType("jsonb");
        e.HasIndex(x => new { x.OrganizationId, x.CreatedAt });
    }
}
