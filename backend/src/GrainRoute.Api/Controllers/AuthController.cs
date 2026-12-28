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
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Api.Controllers;

public sealed record LoginRequest([Required, EmailAddress] string Email, [Required] string Password);

public sealed record RegisterRequest(
    [Required, MaxLength(200)] string OrganizationName,
    [Required, MaxLength(200)] string FullName,
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MinLength(10), MaxLength(128)] string Password);

public sealed record UserDto(Guid Id, string Email, string FullName, UserRole Role, Guid OrganizationId, string OrganizationName,
    bool IsActive, bool OrganizationIsDemo, DateTime? LastLoginAt);

public sealed record AuthResponse(string Token, DateTime ExpiresAt, UserDto User);

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    IAppDbContext db, IPasswordHasher<User> hasher, JwtTokenService tokens, AuditService audit, ICurrentUser current) : ControllerBase
{
    private const string InvalidLogin = "Email or password is incorrect.";

    /// <summary>Creates a new organization and its first Organization Admin.</summary>
    [HttpPost("register"), AllowAnonymous, EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest r, CancellationToken ct)
    {
        PasswordRules.Validate(r.Password);
        var email = r.Email.Trim().ToLowerInvariant();
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, ct))
            throw RequestValidationException.Single("email", "An account with this email already exists.");

        var org = new Organization { Name = r.OrganizationName.Trim() };
        db.Organizations.Add(org);
        db.OrganizationSettings.Add(new OrganizationSettings { OrganizationId = org.Id });
        var user = new User { OrganizationId = org.Id, Email = email, FullName = r.FullName.Trim(), Role = UserRole.OrganizationAdmin, LastLoginAt = DateTime.UtcNow };
        user.PasswordHash = hasher.HashPassword(user, r.Password);
        db.Users.Add(user);
        audit.Log("OrganizationRegistered", nameof(Organization), org.Id.ToString(), new { org.Name, email }, org.Id, user.Id);
        await db.SaveChangesAsync(ct);

        var (token, exp) = tokens.Create(user);
        return Ok(new AuthResponse(token, exp, ToDto(user, org)));
    }

    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest r, CancellationToken ct)
    {
        var email = r.Email.Trim().ToLowerInvariant();
        var user = await db.Users.IgnoreQueryFilters().Include(u => u.Organization).FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null || !user.IsActive)
        {
            audit.Log("LoginFailed", nameof(User), null, new { email });
            await db.SaveChangesAsync(ct);
            return Unauthorized(new ProblemDetails { Status = 401, Title = InvalidLogin });
        }
        var check = hasher.VerifyHashedPassword(user, user.PasswordHash, r.Password);
        if (check == PasswordVerificationResult.Failed)
        {
            audit.Log("LoginFailed", nameof(User), user.Id.ToString(), new { email }, user.OrganizationId, user.Id);
            await db.SaveChangesAsync(ct);
            return Unauthorized(new ProblemDetails { Status = 401, Title = InvalidLogin });
        }
        if (check == PasswordVerificationResult.SuccessRehashNeeded) user.PasswordHash = hasher.HashPassword(user, r.Password);
        user.LastLoginAt = DateTime.UtcNow;
        audit.Log("LoginSucceeded", nameof(User), user.Id.ToString(), null, user.OrganizationId, user.Id);
        await db.SaveChangesAsync(ct);

        var (token, exp) = tokens.Create(user);
        return Ok(new AuthResponse(token, exp, ToDto(user, user.Organization!)));
    }

    /// <summary>Tokens are stateless; logout is recorded for the audit trail and the client discards the token.</summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        audit.Log("Logout", nameof(User), current.UserId.ToString());
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct)
    {
        var user = await db.Users.Include(u => u.Organization).FirstOrDefaultAsync(u => u.Id == current.UserId, ct)
                   ?? throw new NotFoundException("User", current.UserId);
        return ToDto(user, user.Organization!);
    }

    internal static UserDto ToDto(User u, Organization o) =>
        new(u.Id, u.Email, u.FullName, u.Role, u.OrganizationId, o.Name, u.IsActive, o.IsDemo, u.LastLoginAt);
}

public static class PasswordRules
{
    /// <summary>Minimum 10 characters with upper case, lower case and a digit.</summary>
    public static void Validate(string password)
    {
        if (password.Length < 10 || !password.Any(char.IsUpper) || !password.Any(char.IsLower) || !password.Any(char.IsDigit))
            throw RequestValidationException.Single("password", "Password needs at least 10 characters, with upper case, lower case and a number.");
    }
}
