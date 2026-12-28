using System.Text.Json;
using GrainRoute.Application.Abstractions;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GrainRoute.Application.Notifications;

public sealed class NotificationService(IAppDbContext db)
{
    /// <summary>Roles that receive operational alerts.</summary>
    public static readonly UserRole[] OperationalRoles =
        { UserRole.OrganizationAdmin, UserRole.LogisticsManager, UserRole.Dispatcher };

    /// <summary>Adds one in-app notification per active user with a matching role. Caller saves.</summary>
    public async Task NotifyAsync(Guid organizationId, string type, Severity severity, string title, string message,
        string? link, CancellationToken ct, params UserRole[] roles)
    {
        var targetRoles = roles.Length > 0 ? roles : OperationalRoles;
        var users = await db.Users.IgnoreQueryFilters()
            .Where(u => u.OrganizationId == organizationId && u.IsActive && targetRoles.Contains(u.Role))
            .Select(u => u.Id).ToListAsync(ct);
        foreach (var userId in users)
        {
            db.Notifications.Add(new Notification
            {
                OrganizationId = organizationId, UserId = userId, Type = type, Severity = severity,
                Title = title, Message = message, Link = link
            });
        }
    }
}

public sealed class AuditService(IAppDbContext db, ICurrentUser user)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Adds an audit record. Caller saves (so the audit entry commits with the change itself).</summary>
    public void Log(string action, string entityType, string? entityId, object? details = null, Guid? organizationId = null, Guid? userId = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            OrganizationId = organizationId ?? (user.IsAuthenticated ? user.OrganizationId : null),
            UserId = userId ?? (user.IsAuthenticated ? user.UserId : null),
            Action = action, EntityType = entityType, EntityId = entityId,
            DetailsJson = details is null ? null : JsonSerializer.Serialize(details, Json),
            IpAddress = user.IpAddress
        });
    }
}
