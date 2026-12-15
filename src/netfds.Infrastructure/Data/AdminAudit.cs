using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Netfds.Core.Abstractions;
using Netfds.Core.Domain;

namespace Netfds.Infrastructure.Data;

public sealed class AdminAudit(NetfdsDbContext db, IHttpContextAccessor httpContextAccessor) : IAdminAudit
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task RecordAsync(
        string action,
        string summary,
        string? entityType = null,
        string? entityId = null,
        object? data = null,
        CancellationToken cancellationToken = default)
    {
        var user = httpContextAccessor.HttpContext?.User;
        db.AuditEntries.Add(new AuditEntry
        {
            ActorSubject = user?.FindFirstValue(ClaimTypes.NameIdentifier),
            ActorEmail = user?.FindFirstValue(ClaimTypes.Email) ?? user?.FindFirstValue("email"),
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Summary = summary.Length > 1000 ? summary[..1000] : summary,
            DataJson = data is null ? null : JsonSerializer.Serialize(data, JsonOptions),
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
