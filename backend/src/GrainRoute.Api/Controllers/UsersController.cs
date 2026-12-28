using System.ComponentModel.DataAnnotations;
using GrainRoute.Api.Infrastructure;
using GrainRoute.Application.Abstractions;
using GrainRoute.Application.Common;
using GrainRoute.Application.Notifications;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Api.Controllers;

public sealed record CreateUserRequest(
    [Required, EmailAddress, MaxLength(256)] string Email, [Required, MaxLength(200)] string FullName,
    UserRole Role, [Required] string Password);

public sealed record UpdateUserRequest(UserRole Role, bool IsActive, [Required, MaxLength(200)] string FullName);

public sealed record UpdateProfileRequest([Required, MaxLength(200)] string FullName, string? CurrentPassword, string? NewPassword);

[ApiController]
[Route("api/users")]
public sealed class UsersController(IAppDbContext db, IPasswordHasher<User> hasher, ICurrentUser current, AuditService audit) : ControllerBase
{
    [HttpGet, Authorize(Policy = Policies.ManageOrganization)]
    public async Task<IEnumerable<UserDto>> List(CancellationToken ct)
    {
        var org = await db.Organizations.FirstAsync(ct);
        var users = await db.Users.OrderBy(u => u.FullName).ToListAsync(ct);
        return users.Select(u => AuthController.ToDto(u, org));
    }

    [HttpPost, Authorize(Policy = Policies.ManageOrganization)]
    public async Task<ActionResult<UserDto>> Create(CreateUserRequest r, CancellationToken ct)
    {
        if (r.Role == UserRole.SuperAdmin && current.Role != UserRole.SuperAdmin)
            return Forbid();
        PasswordRules.Validate(r.Password);
        var email = r.Email.Trim().ToLowerInvariant();
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, ct))
            throw RequestValidationException.Single("email", "An account with this email already exists.");
        var user = new User { OrganizationId = current.OrganizationId, Email = email, FullName = r.FullName.Trim(), Role = r.Role };
        user.PasswordHash = hasher.HashPassword(user, r.Password);
        db.Users.Add(user);
        audit.Log("UserCreated", nameof(User), user.Id.ToString(), new { email, r.Role });
        await db.SaveChangesAsync(ct);
        return AuthController.ToDto(user, await db.Organizations.FirstAsync(ct));
    }

    [HttpPut("{id:guid}"), Authorize(Policy = Policies.ManageOrganization)]
    public async Task<ActionResult<UserDto>> Update(Guid id, UpdateUserRequest r, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException("User", id);
        if ((r.Role == UserRole.SuperAdmin || user.Role == UserRole.SuperAdmin) && current.Role != UserRole.SuperAdmin) return Forbid();
        if (id == current.UserId && (!r.IsActive || r.Role != user.Role))
            throw new BusinessRuleException("You cannot deactivate yourself or change your own role.");
        user.Role = r.Role;
        user.IsActive = r.IsActive;
        user.FullName = r.FullName.Trim();
        audit.Log("UserUpdated", nameof(User), id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return AuthController.ToDto(user, await db.Organizations.FirstAsync(ct));
    }

    /// <summary>Any user can update their own name and password.</summary>
    [HttpPut("me")]
    public async Task<ActionResult<UserDto>> UpdateProfile(UpdateProfileRequest r, CancellationToken ct)
    {
        var user = await db.Users.Include(u => u.Organization).FirstAsync(u => u.Id == current.UserId, ct);
        user.FullName = r.FullName.Trim();
        if (!string.IsNullOrEmpty(r.NewPassword))
        {
            if (string.IsNullOrEmpty(r.CurrentPassword) ||
                hasher.VerifyHashedPassword(user, user.PasswordHash, r.CurrentPassword) == PasswordVerificationResult.Failed)
                throw RequestValidationException.Single("currentPassword", "Current password is incorrect.");
            PasswordRules.Validate(r.NewPassword);
            user.PasswordHash = hasher.HashPassword(user, r.NewPassword);
            audit.Log("PasswordChanged", nameof(User), user.Id.ToString());
        }
        await db.SaveChangesAsync(ct);
        return AuthController.ToDto(user, user.Organization!);
    }
}

[ApiController]
[Route("api/organization")]
public sealed class OrganizationController(IAppDbContext db, AuditService audit) : ControllerBase
{
    [HttpGet("settings")]
    public async Task<ActionResult<OrganizationSettings>> GetSettings(CancellationToken ct) =>
        await db.OrganizationSettings.AsNoTracking().FirstAsync(ct);

    /// <summary>Business rules (costs, speeds, thresholds) are configurable per organization.</summary>
    [HttpPut("settings"), Authorize(Policy = Policies.ManageOrganization)]
    public async Task<ActionResult<OrganizationSettings>> UpdateSettings(OrganizationSettings r, CancellationToken ct)
    {
        if (r.RiskMediumThreshold >= r.RiskHighThreshold || r.RiskHighThreshold >= r.RiskCriticalThreshold)
            throw RequestValidationException.Single("riskThresholds", "Thresholds must increase: Medium < High < Critical.");
        if (r.BargeMilesPerDay <= 0 || r.RailMilesPerDay <= 0 || r.TruckMilesPerDay <= 0)
            throw RequestValidationException.Single("speeds", "Speeds must be greater than zero.");
        if (new[] { r.DelayPenaltyPerTonPerDay, r.StorageCostPerTonPerDay, r.TransshipmentCostPerTon, r.HandlingCostPerTon }.Any(v => v < 0))
            throw RequestValidationException.Single("costs", "Costs cannot be negative.");

        var s = await db.OrganizationSettings.FirstAsync(ct);
        s.DelayPenaltyPerTonPerDay = r.DelayPenaltyPerTonPerDay;
        s.StorageCostPerTonPerDay = r.StorageCostPerTonPerDay;
        s.TransshipmentCostPerTon = r.TransshipmentCostPerTon;
        s.HandlingCostPerTon = r.HandlingCostPerTon;
        s.BargeMilesPerDay = r.BargeMilesPerDay;
        s.RailMilesPerDay = r.RailMilesPerDay;
        s.RailTerminalDwellDays = r.RailTerminalDwellDays;
        s.TruckMilesPerDay = r.TruckMilesPerDay;
        s.TruckRoadCircuityFactor = r.TruckRoadCircuityFactor;
        s.TransloadDays = r.TransloadDays;
        s.RiskMediumThreshold = r.RiskMediumThreshold;
        s.RiskHighThreshold = r.RiskHighThreshold;
        s.RiskCriticalThreshold = r.RiskCriticalThreshold;
        s.AllowUnconfirmedCapacity = r.AllowUnconfirmedCapacity;
        audit.Log("SettingsUpdated", nameof(OrganizationSettings), s.Id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return s;
    }

    [HttpGet("audit-log"), Authorize(Policy = Policies.ManageOrganization)]
    public async Task<IEnumerable<AuditLog>> Audit([FromServices] ICurrentUser current, [FromQuery] int take = 100, CancellationToken ct = default) =>
        await db.AuditLogs.AsNoTracking().Where(a => a.OrganizationId == current.OrganizationId)
            .OrderByDescending(a => a.CreatedAt).Take(Math.Clamp(take, 1, 500)).ToListAsync(ct);
}
