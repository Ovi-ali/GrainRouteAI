using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using GrainRoute.Application.Abstractions;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace GrainRoute.Api.Infrastructure;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "GrainRoute";
    public string Audience { get; set; } = "GrainRoute.Web";
    public string SigningKey { get; set; } = "";
    public int ExpiryMinutes { get; set; } = 480;
}

public sealed class JwtTokenService(JwtOptions options)
{
    public (string Token, DateTime ExpiresAt) Create(User user)
    {
        var expires = DateTime.UtcNow.AddMinutes(options.ExpiryMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim("name", user.FullName),
            new Claim("role", user.Role.ToString()),
            new Claim("org", user.OrganizationId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(options.Issuer, options.Audience, claims, DateTime.UtcNow, expires, creds);
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

/// <summary>Reads the signed-in user from the validated JWT.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true && OrganizationId != Guid.Empty;
    public Guid UserId => Guid.TryParse(Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : Guid.Empty;
    public Guid OrganizationId => Guid.TryParse(Principal?.FindFirstValue("org"), out var id) ? id : Guid.Empty;
    public UserRole Role => Enum.TryParse<UserRole>(Principal?.FindFirstValue("role"), out var r) ? r : UserRole.ReadOnly;
    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}

/// <summary>Role-based authorization policies. Any signed-in user can read their organization's data.</summary>
public static class Policies
{
    public const string ManageOrganization = nameof(ManageOrganization);
    public const string ManageNetwork = nameof(ManageNetwork);
    public const string ManageShipments = nameof(ManageShipments);
    public const string ApproveRecovery = nameof(ApproveRecovery);
    public const string Simulate = nameof(Simulate);
    public const string ManageReferenceData = nameof(ManageReferenceData);

    private static string[] R(params UserRole[] roles) => roles.Select(r => r.ToString()).ToArray();

    public static void Configure(AuthorizationOptions o)
    {
        o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        o.AddPolicy(ManageOrganization, p => p.RequireRole(R(UserRole.SuperAdmin, UserRole.OrganizationAdmin)));
        o.AddPolicy(ManageNetwork, p => p.RequireRole(R(UserRole.SuperAdmin, UserRole.OrganizationAdmin)));
        o.AddPolicy(ManageReferenceData, p => p.RequireRole(R(UserRole.SuperAdmin)));
        o.AddPolicy(ManageShipments, p => p.RequireRole(R(UserRole.SuperAdmin, UserRole.OrganizationAdmin, UserRole.LogisticsManager, UserRole.Dispatcher)));
        o.AddPolicy(ApproveRecovery, p => p.RequireRole(R(UserRole.SuperAdmin, UserRole.OrganizationAdmin, UserRole.LogisticsManager, UserRole.Dispatcher)));
        o.AddPolicy(Simulate, p => p.RequireRole(R(UserRole.SuperAdmin, UserRole.OrganizationAdmin, UserRole.LogisticsManager)));
    }
}
