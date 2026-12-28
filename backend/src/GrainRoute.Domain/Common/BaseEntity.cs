namespace GrainRoute.Domain.Common;

/// <summary>Base type for every stored entity. All timestamps are UTC.</summary>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Marks data that belongs to exactly one organization (tenant).
/// The DbContext applies a global query filter so an organization only ever sees its own rows.
/// </summary>
public interface ITenantOwned
{
    Guid OrganizationId { get; set; }
}

/// <summary>
/// Marks data that may be public (OrganizationId == null, e.g. official waterway notices)
/// or private to one organization (e.g. a simulated disruption created by that organization).
/// </summary>
public interface IOptionallyTenantOwned
{
    Guid? OrganizationId { get; set; }
}
