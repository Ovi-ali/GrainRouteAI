using System.Text.Json;
using GrainRoute.Api.Infrastructure;
using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Common;
using GrainRoute.Application.Recovery;
using GrainRoute.Application.Risk;
using GrainRoute.Application.Shipments;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Api.Controllers;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record ShipmentListItem(
    Guid Id, string ReferenceNumber, string Customer, string Commodity, decimal QuantityTons, string Origin, string Destination,
    TransportMode Mode, ShipmentStatus Status, DateTime PlannedDepartureAt, DateTime ExpectedArrivalAt, DateTime DeliveryDeadline,
    DeliveryCommitment Commitment, decimal TransportationCost, int? RiskScore, RiskLevel? RiskLevel);

[ApiController]
[Route("api/shipments")]
public sealed class ShipmentsController(
    IAppDbContext db, ShipmentService shipments, RiskAssessmentService risk, RecoveryService recovery, ICurrentUser current) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [HttpGet]
    public async Task<PagedResult<ShipmentListItem>> List(
        [FromQuery] string? search, [FromQuery] ShipmentStatus? status, [FromQuery] TransportMode? mode,
        [FromQuery] int? commodityId, [FromQuery] Guid? customerId, [FromQuery] RiskLevel? riskLevel,
        [FromQuery] bool? atRiskOnly, [FromQuery] string sort = "deadline", [FromQuery] string dir = "asc",
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var q = db.Shipments.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = $"%{search.Trim()}%";
            q = q.Where(x => EF.Functions.ILike(x.ReferenceNumber, s) || EF.Functions.ILike(x.Customer!.Name, s)
                             || EF.Functions.ILike(x.OriginTerminal!.Name, s) || EF.Functions.ILike(x.DestinationTerminal!.Name, s));
        }
        if (status.HasValue) q = q.Where(x => x.Status == status);
        if (mode.HasValue) q = q.Where(x => x.Mode == mode);
        if (commodityId.HasValue) q = q.Where(x => x.CommodityId == commodityId);
        if (customerId.HasValue) q = q.Where(x => x.CustomerId == customerId);
        if (riskLevel.HasValue) q = q.Where(x => x.CurrentRiskLevel == riskLevel);
        if (atRiskOnly == true)
            q = q.Where(x => x.Status == ShipmentStatus.AtRisk || x.Status == ShipmentStatus.Delayed || x.Status == ShipmentStatus.RecoveryRequired);

        var desc = dir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        q = (sort.ToLowerInvariant(), desc) switch
        {
            ("reference", false) => q.OrderBy(x => x.ReferenceNumber), ("reference", true) => q.OrderByDescending(x => x.ReferenceNumber),
            ("quantity", false) => q.OrderBy(x => x.QuantityTons), ("quantity", true) => q.OrderByDescending(x => x.QuantityTons),
            ("departure", false) => q.OrderBy(x => x.PlannedDepartureAt), ("departure", true) => q.OrderByDescending(x => x.PlannedDepartureAt),
            ("risk", false) => q.OrderBy(x => x.CurrentRiskScore), ("risk", true) => q.OrderByDescending(x => x.CurrentRiskScore),
            ("status", false) => q.OrderBy(x => x.Status), ("status", true) => q.OrderByDescending(x => x.Status),
            (_, true) => q.OrderByDescending(x => x.DeliveryDeadline),
            _ => q.OrderBy(x => x.DeliveryDeadline)
        };

        var total = await q.CountAsync(ct);
        var items = await q.Skip((page - 1) * pageSize).Take(pageSize).Select(x => new ShipmentListItem(
            x.Id, x.ReferenceNumber, x.Customer!.Name, x.Commodity!.Name, x.QuantityTons, x.OriginTerminal!.Name, x.DestinationTerminal!.Name,
            x.Mode, x.Status, x.PlannedDepartureAt, x.ExpectedArrivalAt, x.DeliveryDeadline, x.Commitment, x.TransportationCost,
            x.CurrentRiskScore, x.CurrentRiskLevel)).ToListAsync(ct);
        return new PagedResult<ShipmentListItem>(items, page, pageSize, total);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var s = await db.Shipments.AsNoTracking()
            .Include(x => x.Customer).Include(x => x.Commodity).Include(x => x.OriginTerminal).Include(x => x.DestinationTerminal)
            .Include(x => x.RouteSegments).ThenInclude(r => r.WaterwaySegment)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Shipment", id);
        var events = await db.ShipmentEvents.AsNoTracking().Where(e => e.ShipmentId == id).OrderByDescending(e => e.OccurredAt).ToListAsync(ct);
        var assessment = await db.ShipmentRiskAssessments.AsNoTracking().Where(a => a.ShipmentId == id)
            .OrderByDescending(a => a.AssessedAt).FirstOrDefaultAsync(ct);
        var disruptions = await db.DisruptionAffectedShipments.AsNoTracking().Where(a => a.ShipmentId == id)
            .Select(a => new { a.Disruption!.Id, a.Disruption.Title, a.Disruption.Type, a.Disruption.Severity, a.Disruption.Status,
                a.Disruption.IsSimulated, a.EstimatedDelayHours, a.Explanation, a.Disruption.StartedAt })
            .OrderByDescending(a => a.StartedAt).ToListAsync(ct);
        var recs = await db.RecoveryRecommendations.AsNoTracking().Where(r => r.ShipmentId == id)
            .OrderByDescending(r => r.GeneratedAt).Select(r => new { r.Id, r.Status, r.GeneratedAt, r.DecidedAt, r.SolverStatus }).ToListAsync(ct);

        return Ok(new
        {
            s.Id, s.ReferenceNumber, customer = new { s.Customer!.Id, s.Customer.Name }, commodity = s.Commodity,
            s.QuantityTons, origin = TerminalDto.From(s.OriginTerminal!), destination = TerminalDto.From(s.DestinationTerminal!),
            s.Mode, s.Status, s.PlannedDepartureAt, s.ExpectedArrivalAt, s.ActualArrivalAt, s.DeliveryDeadline, s.Commitment,
            s.CommitmentNotes, s.TransportationCost, s.EquipmentReference, s.RouteDistanceMiles, riskScore = s.CurrentRiskScore,
            riskLevel = s.CurrentRiskLevel,
            route = s.RouteSegments.OrderBy(r => r.Sequence).Select(r => new
            {
                r.Sequence, r.WaterwaySegment!.Id, r.WaterwaySegment.Code, r.WaterwaySegment.Name, r.WaterwaySegment.LengthMiles,
                coordinates = GeoDto.Line(r.WaterwaySegment.Geometry)
            }),
            latestRiskAssessment = assessment is null ? null : RiskDto(assessment),
            disruptions, recommendations = recs, events
        });
    }

    [HttpPost, Authorize(Policy = Policies.ManageShipments)]
    public async Task<IActionResult> Create(CreateShipmentRequest r, CancellationToken ct)
    {
        var s = await shipments.CreateAsync(current.OrganizationId, current.UserId, r, ct);
        return CreatedAtAction(nameof(Get), new { id = s.Id }, new { s.Id, s.ReferenceNumber, s.Status, s.CurrentRiskLevel });
    }

    [HttpPut("{id:guid}/status"), Authorize(Policy = Policies.ManageShipments)]
    public async Task<IActionResult> UpdateStatus(Guid id, UpdateShipmentStatusRequest r, CancellationToken ct)
    {
        var s = await shipments.UpdateStatusAsync(id, current.UserId, r, ct);
        return Ok(new { s.Id, s.Status, s.ActualArrivalAt });
    }

    [HttpPost("{id:guid}/risk-assessment"), Authorize(Policy = Policies.ManageShipments)]
    public async Task<IActionResult> Assess(Guid id, CancellationToken ct)
    {
        if (!await db.Shipments.AnyAsync(s => s.Id == id, ct)) throw new NotFoundException("Shipment", id);
        var a = await risk.AssessAsync(current.OrganizationId, id, ct);
        await db.SaveChangesAsync(ct);
        return Ok(RiskDto(a));
    }

    [HttpGet("{id:guid}/risk-assessments")]
    public async Task<IActionResult> RiskHistory(Guid id, CancellationToken ct) =>
        Ok((await db.ShipmentRiskAssessments.AsNoTracking().Where(a => a.ShipmentId == id).OrderByDescending(a => a.AssessedAt)
            .Take(50).ToListAsync(ct)).Select(RiskDto));

    /// <summary>Runs the recovery engine now (also runs automatically when a disruption makes the shipment High risk).</summary>
    [HttpPost("{id:guid}/recovery"), Authorize(Policy = Policies.ManageShipments)]
    public async Task<IActionResult> GenerateRecovery(Guid id, CancellationToken ct)
    {
        if (!await db.Shipments.AnyAsync(s => s.Id == id, ct)) throw new NotFoundException("Shipment", id);
        var rec = await recovery.GenerateAsync(current.OrganizationId, id, null, ct);
        return Ok(new { rec.Id, rec.Status, rec.SolverStatus });
    }

    private static object RiskDto(ShipmentRiskAssessment a) => new
    {
        a.Id, a.Score, a.Level, a.PredictedArrivalAt, a.EstimatedDelayHours, a.AffectedSegment,
        confidence = new { level = a.ConfidenceLevel, note = a.ConfidenceNote },
        factors = JsonSerializer.Deserialize<JsonElement>(a.FactorsJson), a.ModelVersion, a.AssessedAt
    };
}
