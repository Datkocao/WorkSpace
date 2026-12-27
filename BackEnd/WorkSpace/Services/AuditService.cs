using System.Text.Json;
using WorkSpace.Data;
using WorkSpace.Models;

namespace WorkSpace.Services;

public interface IAuditService
{
    /// <summary>Chỉ thêm vào DbContext; người gọi SaveChanges trong cùng transaction với thao tác.</summary>
    void Add(Guid? organizationId, Guid actorUserId, string action, string entityType, Guid entityId, object? data = null);
}

public class AuditService(AppDbContext db, IHttpContextAccessor http) : IAuditService
{
    public void Add(Guid? organizationId, Guid actorUserId, string action, string entityType, Guid entityId, object? data = null) =>
        db.AuditLogs.Add(new AuditLog
        {
            OrganizationId = organizationId,
            ActorUserId = actorUserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            DataJson = data is null ? null : JsonSerializer.Serialize(data),
            IpAddress = http.HttpContext?.Connection.RemoteIpAddress?.ToString(),
        });
}
