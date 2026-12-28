using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using GrainRoute.Api.Infrastructure;
using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Common;
using GrainRoute.Application.Recovery;
using GrainRoute.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Api.Controllers;

public sealed record DecisionRequest(Guid? ScenarioId, [MaxLength(1000)] string? Comment);

[ApiController]
[Route("api/recovery")]
public sealed class RecoveryController(IAppDbContext db, RecoveryService recovery, ICurrentUser current) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] RecommendationStatus? status, CancellationToken ct)
    {
        var q = db.RecoveryRecommendations.AsNoTracking().AsQueryable();
        q = status.HasValue ? q.Where(r => r.Status == status) : q.Where(r => r.Status != RecommendationStatus.Superseded);
        return Ok(await q.OrderByDescending(r => r.GeneratedAt).Take(100).Select(r => new
        {
            r.Id, r.ShipmentId, r.Shipment!.ReferenceNumber, r.Shipment.QuantityTons, commodity = r.Shipment.Commodity!.Name,
            r.Status, r.GeneratedAt, r.DecidedAt, r.SolverStatus,
            recommended = r.Scenarios.Where(s => s.Id == r.RecommendedScenarioId)
                .Select(s => new { s.Name, s.TotalCost, s.AdditionalCostVsOriginal, s.ExpectedDeliveryAt, s.MeetsDeadline, s.CapacityConfirmed })
                .FirstOrDefault()
        }).ToListAsync(ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var r = await db.RecoveryRecommendations.AsNoTracking().Include(x => x.Scenarios)
            .Include(x => x.Shipment).ThenInclude(s => s!.Commodity)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Recommendation", id);
        var decidedBy = r.DecidedByUserId is null ? null
            : await db.Users.Where(u => u.Id == r.DecidedByUserId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        var s = r.Shipment!;
        return Ok(new
        {
            r.Id, r.Status, r.GeneratedAt, r.SolverStatus, r.RecommendedScenarioId, r.TriggerDisruptionId,
            explanation = r.Explanation.Split('\n', StringSplitOptions.RemoveEmptyEntries),
            inputs = JsonSerializer.Deserialize<JsonElement>(r.InputsJson),
            r.DecidedAt, decidedBy, r.DecisionComment,
            shipment = new
            {
                s.Id, s.ReferenceNumber, s.QuantityTons, commodity = s.Commodity!.Name, s.Mode, s.Status, s.ExpectedArrivalAt,
                s.DeliveryDeadline, s.Commitment, s.TransportationCost
            },
            scenarios = r.Scenarios.OrderBy(x => x.Rank).Select(x => new
            {
                x.Id, x.Rank, x.Name, x.Kind, x.IsFeasible, x.FeasibilityNotes, x.TransportCost, x.TransshipmentCost, x.HandlingCost,
                x.StorageCost, x.DelayPenalty, x.TotalCost, x.AdditionalCostVsOriginal, x.ExpectedDeliveryAt, x.EstimatedDelayHours,
                x.MeetsDeadline, x.CapacityConfirmed, x.AvailableCapacityTons, allocations = JsonSerializer.Deserialize<JsonElement>(x.AllocationsJson),
                x.Explanation, isRecommended = x.Id == r.RecommendedScenarioId
            })
        });
    }

    /// <summary>Approve the recommended scenario (or another feasible scenario). Human approval is always required.</summary>
    [HttpPost("{id:guid}/approve"), Authorize(Policy = Policies.ApproveRecovery)]
    public async Task<IActionResult> Approve(Guid id, DecisionRequest r, CancellationToken ct)
    {
        var rec = await recovery.DecideAsync(current.OrganizationId, id, current.UserId, true, r.ScenarioId, r.Comment, ct);
        return Ok(new { rec.Id, rec.Status, rec.RecommendedScenarioId, rec.DecidedAt });
    }

    [HttpPost("{id:guid}/reject"), Authorize(Policy = Policies.ApproveRecovery)]
    public async Task<IActionResult> Reject(Guid id, DecisionRequest r, CancellationToken ct)
    {
        var rec = await recovery.DecideAsync(current.OrganizationId, id, current.UserId, false, null, r.Comment, ct);
        return Ok(new { rec.Id, rec.Status, rec.DecidedAt });
    }
}

[ApiController]
[Route("api/notifications")]
public sealed class NotificationsController(IAppDbContext db, ICurrentUser current) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Mine([FromQuery] bool unreadOnly = false, CancellationToken ct = default)
    {
        var q = db.Notifications.AsNoTracking().Where(n => n.UserId == current.UserId);
        if (unreadOnly) q = q.Where(n => !n.IsRead);
        var items = await q.OrderByDescending(n => n.CreatedAt).Take(50)
            .Select(n => new { n.Id, n.Type, n.Severity, n.Title, n.Message, n.Link, n.IsRead, n.CreatedAt }).ToListAsync(ct);
        var unread = await db.Notifications.CountAsync(n => n.UserId == current.UserId && !n.IsRead, ct);
        return Ok(new { unread, items });
    }

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken ct)
    {
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == current.UserId, ct)
                ?? throw new NotFoundException("Notification", id);
        n.IsRead = true;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        await db.Notifications.Where(n => n.UserId == current.UserId && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true), ct);
        return NoContent();
    }
}
