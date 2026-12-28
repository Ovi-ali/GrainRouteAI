using System.ComponentModel.DataAnnotations;
using GrainRoute.Api.Infrastructure;
using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Common;
using GrainRoute.Application.Notifications;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Api.Controllers;

public sealed record SegmentUpdateRequest(NavigationStatus NavigationStatus, [MaxLength(1000)] string? NavigationRestrictions,
    decimal? LowWaterStageFt, decimal? CriticalLowStageFt, decimal? FloodStageFt);

public sealed record TerminalRequest(
    [Required, MaxLength(200)] string Name, [Required, MaxLength(40)] string Code, TerminalType Type,
    [MaxLength(100)] string City, [MaxLength(40)] string State,
    [Range(-90, 90)] double Latitude, [Range(-180, 180)] double Longitude,
    bool SupportsBarge, bool SupportsRail, bool SupportsTruck, Guid? WaterwaySegmentId, decimal? RiverMile,
    [Range(0, 10_000_000)] decimal LoadingCapacityTonsPerDay, [Range(0, 10_000_000)] decimal UnloadingCapacityTonsPerDay,
    [Range(0, 100_000_000)] decimal StorageCapacityTons, [Range(0, 100_000_000)] decimal AvailableStorageTons,
    OperatingStatus OperatingStatus);

public sealed record FacilityRequest([Required, MaxLength(200)] string Name, string City, string State,
    [Range(-90, 90)] double Latitude, [Range(-180, 180)] double Longitude, List<string> CommodityCodes,
    [Range(0, 100_000_000)] decimal StorageCapacityTons, [Range(0, 100_000_000)] decimal AvailableCapacityTons);

public sealed record RailCorridorRequest([Required, MaxLength(200)] string Name, [Required, MaxLength(200)] string RailroadOperator,
    Guid OriginTerminalId, Guid DestinationTerminalId, [Range(1, 5000)] decimal DistanceMiles, OperatingStatus ServiceStatus,
    [MaxLength(1000)] string? KnownRestrictions);

public sealed record CustomerRequest([Required, MaxLength(200)] string Name, [EmailAddress] string? ContactEmail, string? Notes);

public sealed record RateRequest(TransportMode Mode, [Required, MaxLength(200)] string Description, [Range(0, 100)] decimal RatePerTonMile,
    [Range(0, 1000)] decimal FixedCostPerTon, [Required, MaxLength(200)] string Source, DateTime ValidFrom, DateTime? ValidTo);

public sealed record CapacityOfferRequest(TransportMode Mode, [Required, MaxLength(200)] string Description, Guid? RailCorridorId,
    Guid? FromTerminalId, Guid? ToTerminalId, [Range(0, 10_000_000)] decimal AvailableTons, DateTime AvailableFrom, DateTime AvailableTo,
    bool IsConfirmed, List<string>? CommodityCodes, [Range(0, 1_000_000)] decimal MinimumLotTons, [Required, MaxLength(200)] string Source);

[ApiController]
[Route("api/network")]
public sealed class NetworkController(IAppDbContext db, AuditService audit, ICurrentUser current) : ControllerBase
{
    // ---------------- Waterways (public reference data) ----------------
    [HttpGet("waterways")]
    public async Task<IActionResult> Waterways(CancellationToken ct)
    {
        var active = await db.Disruptions.AsNoTracking().Where(d => d.Status == DisruptionStatus.Active)
            .Select(d => new { d.Id, d.WaterwaySegmentId, d.LockId, d.Type, d.Severity, d.Title, d.IsSimulated }).ToListAsync(ct);
        var ways = await db.Waterways.AsNoTracking().Include(w => w.Segments).ThenInclude(s => s.Locks).OrderBy(w => w.Name).ToListAsync(ct);
        return Ok(ways.Select(w => new
        {
            w.Id, w.Name, w.Code,
            segments = w.Segments.OrderByDescending(s => s.StartRiverMile).Select(s => new
            {
                s.Id, s.Code, s.Name, s.UpstreamNode, s.DownstreamNode, s.StartRiverMile, s.EndRiverMile, s.LengthMiles,
                s.NavigationStatus, s.NavigationRestrictions, s.ReferenceGauge, s.CurrentStageFt, s.StageObservedAt, s.StageIsSimulated,
                s.LowWaterStageFt, s.CriticalLowStageFt, s.FloodStageFt, coordinates = GeoDto.Line(s.Geometry),
                activeDisruptions = active.Where(d => d.WaterwaySegmentId == s.Id),
                locks = s.Locks.OrderByDescending(l => l.RiverMile).Select(l => new
                {
                    l.Id, l.Name, l.RiverMile, l.Status, location = GeoDto.Point(l.Location),
                    activeDisruptions = active.Where(d => d.LockId == l.Id)
                })
            })
        }));
    }

    [HttpPut("segments/{id:guid}"), Authorize(Policy = Policies.ManageReferenceData)]
    public async Task<IActionResult> UpdateSegment(Guid id, SegmentUpdateRequest r, CancellationToken ct)
    {
        var s = await db.WaterwaySegments.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Segment", id);
        if (r.CriticalLowStageFt.HasValue && r.LowWaterStageFt.HasValue && r.CriticalLowStageFt >= r.LowWaterStageFt)
            throw RequestValidationException.Single("criticalLowStageFt", "Critical low stage must be below the low-water stage.");
        s.NavigationStatus = r.NavigationStatus;
        s.NavigationRestrictions = r.NavigationRestrictions;
        s.LowWaterStageFt = r.LowWaterStageFt;
        s.CriticalLowStageFt = r.CriticalLowStageFt;
        s.FloodStageFt = r.FloodStageFt;
        audit.Log("SegmentUpdated", nameof(WaterwaySegment), id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------------- Terminals ----------------
    [HttpGet("terminals")]
    public async Task<IEnumerable<TerminalDto>> Terminals(CancellationToken ct) =>
        (await db.Terminals.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct)).Select(TerminalDto.From);

    [HttpPost("terminals"), Authorize(Policy = Policies.ManageNetwork)]
    public async Task<ActionResult<TerminalDto>> CreateTerminal(TerminalRequest r, CancellationToken ct)
    {
        var t = new Terminal { OrganizationId = current.OrganizationId };
        await ApplyTerminalAsync(t, r, ct);
        db.Terminals.Add(t);
        audit.Log("TerminalCreated", nameof(Terminal), t.Id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return TerminalDto.From(t);
    }

    [HttpPut("terminals/{id:guid}"), Authorize(Policy = Policies.ManageNetwork)]
    public async Task<ActionResult<TerminalDto>> UpdateTerminal(Guid id, TerminalRequest r, CancellationToken ct)
    {
        var t = await db.Terminals.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Terminal", id);
        await ApplyTerminalAsync(t, r, ct);
        audit.Log("TerminalUpdated", nameof(Terminal), id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return TerminalDto.From(t);
    }

    private async Task ApplyTerminalAsync(Terminal t, TerminalRequest r, CancellationToken ct)
    {
        if (r.AvailableStorageTons > r.StorageCapacityTons)
            throw RequestValidationException.Single("availableStorageTons", "Available storage cannot exceed storage capacity.");
        if (r.SupportsBarge && r.WaterwaySegmentId is null)
            throw RequestValidationException.Single("waterwaySegmentId", "Barge terminals must be placed on a waterway segment.");
        if (r.WaterwaySegmentId is { } segId && !await db.WaterwaySegments.AnyAsync(s => s.Id == segId, ct))
            throw RequestValidationException.Single("waterwaySegmentId", "Waterway segment not found.");
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.Terminals.AnyAsync(x => x.Code == code && x.Id != t.Id, ct))
            throw RequestValidationException.Single("code", "Terminal code is already used.");
        t.Name = r.Name.Trim(); t.Code = code; t.Type = r.Type; t.City = r.City; t.State = r.State;
        t.Location = GeoDto.ToPoint(r.Latitude, r.Longitude);
        t.SupportsBarge = r.SupportsBarge; t.SupportsRail = r.SupportsRail; t.SupportsTruck = r.SupportsTruck;
        t.WaterwaySegmentId = r.WaterwaySegmentId; t.RiverMile = r.RiverMile;
        t.LoadingCapacityTonsPerDay = r.LoadingCapacityTonsPerDay; t.UnloadingCapacityTonsPerDay = r.UnloadingCapacityTonsPerDay;
        t.StorageCapacityTons = r.StorageCapacityTons; t.AvailableStorageTons = r.AvailableStorageTons; t.OperatingStatus = r.OperatingStatus;
        t.IsSimulated = false;
    }

    // ---------------- Grain facilities ----------------
    [HttpGet("facilities")]
    public async Task<IActionResult> Facilities(CancellationToken ct) =>
        Ok((await db.GrainFacilities.AsNoTracking().OrderBy(f => f.Name).ToListAsync(ct)).Select(f => new
        {
            f.Id, f.Name, f.City, f.State, location = GeoDto.Point(f.Location), f.CommodityCodes, f.StorageCapacityTons,
            f.AvailableCapacityTons, f.IsSimulated
        }));

    [HttpPost("facilities"), Authorize(Policy = Policies.ManageNetwork)]
    public async Task<IActionResult> CreateFacility(FacilityRequest r, CancellationToken ct)
    {
        if (r.AvailableCapacityTons > r.StorageCapacityTons)
            throw RequestValidationException.Single("availableCapacityTons", "Available capacity cannot exceed storage capacity.");
        var valid = await db.Commodities.Select(c => c.Code).ToListAsync(ct);
        if (r.CommodityCodes.Any(c => !valid.Contains(c)))
            throw RequestValidationException.Single("commodityCodes", $"Allowed codes: {string.Join(", ", valid)}.");
        var f = new GrainFacility
        {
            OrganizationId = current.OrganizationId, Name = r.Name.Trim(), City = r.City, State = r.State,
            Location = GeoDto.ToPoint(r.Latitude, r.Longitude), CommodityCodes = r.CommodityCodes,
            StorageCapacityTons = r.StorageCapacityTons, AvailableCapacityTons = r.AvailableCapacityTons
        };
        db.GrainFacilities.Add(f);
        audit.Log("FacilityCreated", nameof(GrainFacility), f.Id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return Ok(new { f.Id });
    }

    // ---------------- Rail corridors ----------------
    [HttpGet("rail-corridors")]
    public async Task<IActionResult> RailCorridors(CancellationToken ct) =>
        Ok(await db.RailCorridors.AsNoTracking().OrderBy(r => r.Name).Select(r => new
        {
            r.Id, r.Name, r.RailroadOperator, r.OriginTerminalId, origin = r.OriginTerminal!.Name, r.DestinationTerminalId,
            destination = r.DestinationTerminal!.Name, r.DistanceMiles, r.ServiceStatus, r.KnownRestrictions, r.IsSimulated
        }).ToListAsync(ct));

    [HttpPost("rail-corridors"), Authorize(Policy = Policies.ManageNetwork)]
    public async Task<IActionResult> CreateRailCorridor(RailCorridorRequest r, CancellationToken ct)
    {
        if (r.OriginTerminalId == r.DestinationTerminalId)
            throw RequestValidationException.Single("destinationTerminalId", "Destination must differ from origin.");
        var ok = await db.Terminals.CountAsync(t => (t.Id == r.OriginTerminalId || t.Id == r.DestinationTerminalId) && t.SupportsRail, ct);
        if (ok != 2) throw RequestValidationException.Single("originTerminalId", "Both terminals must exist and support rail.");
        var c = new RailCorridor
        {
            OrganizationId = current.OrganizationId, Name = r.Name.Trim(), RailroadOperator = r.RailroadOperator.Trim(),
            OriginTerminalId = r.OriginTerminalId, DestinationTerminalId = r.DestinationTerminalId, DistanceMiles = r.DistanceMiles,
            ServiceStatus = r.ServiceStatus, KnownRestrictions = r.KnownRestrictions
        };
        db.RailCorridors.Add(c);
        audit.Log("RailCorridorCreated", nameof(RailCorridor), c.Id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return Ok(new { c.Id });
    }

    [HttpPut("rail-corridors/{id:guid}/status"), Authorize(Policy = Policies.ManageNetwork)]
    public async Task<IActionResult> UpdateRailStatus(Guid id, [FromBody] RailCorridorRequest r, CancellationToken ct)
    {
        var c = await db.RailCorridors.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Rail corridor", id);
        c.ServiceStatus = r.ServiceStatus; c.KnownRestrictions = r.KnownRestrictions; c.DistanceMiles = r.DistanceMiles;
        c.Name = r.Name; c.RailroadOperator = r.RailroadOperator;
        audit.Log("RailCorridorUpdated", nameof(RailCorridor), id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}

[ApiController]
[Route("api")]
public sealed class ReferenceController(IAppDbContext db, AuditService audit, ICurrentUser current) : ControllerBase
{
    [HttpGet("commodities")]
    public async Task<IEnumerable<Commodity>> Commodities(CancellationToken ct) => await db.Commodities.OrderBy(c => c.Id).ToListAsync(ct);

    [HttpGet("customers")]
    public async Task<IActionResult> Customers(CancellationToken ct) =>
        Ok(await db.Customers.AsNoTracking().OrderBy(c => c.Name).Select(c => new { c.Id, c.Name, c.ContactEmail, c.Notes }).ToListAsync(ct));

    [HttpPost("customers"), Authorize(Policy = Policies.ManageShipments)]
    public async Task<IActionResult> CreateCustomer(CustomerRequest r, CancellationToken ct)
    {
        var name = r.Name.Trim();
        if (await db.Customers.AnyAsync(c => c.Name == name, ct))
            throw RequestValidationException.Single("name", "A customer with this name already exists.");
        var c = new Customer { OrganizationId = current.OrganizationId, Name = name, ContactEmail = r.ContactEmail, Notes = r.Notes };
        db.Customers.Add(c);
        audit.Log("CustomerCreated", nameof(Customer), c.Id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return Ok(new { c.Id, c.Name, c.ContactEmail, c.Notes });
    }

    [HttpGet("rates")]
    public async Task<IEnumerable<TransportationRate>> Rates(CancellationToken ct) =>
        await db.TransportationRates.AsNoTracking().OrderBy(r => r.Mode).ThenByDescending(r => r.ValidFrom).ToListAsync(ct);

    [HttpPost("rates"), Authorize(Policy = Policies.ManageNetwork)]
    public async Task<IActionResult> CreateRate(RateRequest r, CancellationToken ct)
    {
        if (r.Mode == TransportMode.Multimodal) throw RequestValidationException.Single("mode", "Rates are per single mode.");
        if (r.ValidTo.HasValue && r.ValidTo <= r.ValidFrom) throw RequestValidationException.Single("validTo", "ValidTo must be after ValidFrom.");
        var rate = new TransportationRate
        {
            OrganizationId = current.OrganizationId, Mode = r.Mode, Description = r.Description, RatePerTonMile = r.RatePerTonMile,
            FixedCostPerTon = r.FixedCostPerTon, Source = r.Source, IsSimulated = false,
            ValidFrom = DateTime.SpecifyKind(r.ValidFrom, DateTimeKind.Utc), ValidTo = r.ValidTo.HasValue ? DateTime.SpecifyKind(r.ValidTo.Value, DateTimeKind.Utc) : null
        };
        db.TransportationRates.Add(rate);
        audit.Log("RateCreated", nameof(TransportationRate), rate.Id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return Ok(rate);
    }

    [HttpGet("capacity-offers")]
    public async Task<IActionResult> CapacityOffers(CancellationToken ct) =>
        Ok(await db.CapacityOffers.AsNoTracking().OrderBy(o => o.Mode).Select(o => new
        {
            o.Id, o.Mode, o.Description, o.RailCorridorId, railCorridor = o.RailCorridor != null ? o.RailCorridor.Name : null,
            o.FromTerminalId, o.ToTerminalId, toTerminal = o.ToTerminal != null ? o.ToTerminal.Name : null, o.AvailableTons,
            o.AvailableFrom, o.AvailableTo, o.IsConfirmed, o.CommodityCodes, o.MinimumLotTons, o.Source, o.IsSimulated
        }).ToListAsync(ct));

    [HttpPost("capacity-offers"), Authorize(Policy = Policies.ManageShipments)]
    public async Task<IActionResult> CreateCapacityOffer(CapacityOfferRequest r, CancellationToken ct)
    {
        if (r.AvailableTo <= r.AvailableFrom) throw RequestValidationException.Single("availableTo", "AvailableTo must be after AvailableFrom.");
        if (r.Mode == TransportMode.Rail && r.RailCorridorId is null)
            throw RequestValidationException.Single("railCorridorId", "Rail capacity must name a rail corridor.");
        if (r.Mode == TransportMode.Truck && r.ToTerminalId is null)
            throw RequestValidationException.Single("toTerminalId", "Truck capacity must name the terminal the trucks deliver to.");
        var o = new CapacityOffer
        {
            OrganizationId = current.OrganizationId, Mode = r.Mode, Description = r.Description, RailCorridorId = r.RailCorridorId,
            FromTerminalId = r.FromTerminalId, ToTerminalId = r.ToTerminalId, AvailableTons = r.AvailableTons,
            AvailableFrom = DateTime.SpecifyKind(r.AvailableFrom, DateTimeKind.Utc), AvailableTo = DateTime.SpecifyKind(r.AvailableTo, DateTimeKind.Utc),
            IsConfirmed = r.IsConfirmed, CommodityCodes = r.CommodityCodes ?? new(), MinimumLotTons = r.MinimumLotTons, Source = r.Source
        };
        db.CapacityOffers.Add(o);
        audit.Log("CapacityOfferCreated", nameof(CapacityOffer), o.Id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return Ok(new { o.Id });
    }

    [HttpDelete("capacity-offers/{id:guid}"), Authorize(Policy = Policies.ManageShipments)]
    public async Task<IActionResult> DeleteCapacityOffer(Guid id, CancellationToken ct)
    {
        var o = await db.CapacityOffers.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Capacity offer", id);
        db.CapacityOffers.Remove(o);
        audit.Log("CapacityOfferDeleted", nameof(CapacityOffer), id.ToString());
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("equipment")]
    public async Task<IEnumerable<EquipmentUnit>> Equipment(CancellationToken ct) =>
        await db.EquipmentUnits.AsNoTracking().OrderBy(e => e.Type).ThenBy(e => e.Reference).ToListAsync(ct);
}
