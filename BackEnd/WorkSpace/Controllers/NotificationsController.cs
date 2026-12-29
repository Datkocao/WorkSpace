using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WorkSpace.Data;
using WorkSpace.Extensions;

namespace WorkSpace.Controllers;

[Authorize]
[Route("api/v1/me/notifications")]
public class NotificationsController(AppDbContext db) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var userId = User.GetUserId();
        // Đã rời tổ chức thì không xem thông báo của tổ chức đó nữa.
        var mine = db.Notifications.AsNoTracking().Where(n => n.UserId == userId
            && db.OrganizationMembers.Any(m => m.OrganizationId == n.OrganizationId && m.UserId == userId
                && m.Status == Models.MemberStatus.Active));
        var unread = await mine.CountAsync(x => x.ReadAt == null, ct);
        var items = await mine.OrderByDescending(x => x.CreatedAt).Take(30).ToListAsync(ct);

        return Ok(new
        {
            unread,
            items = items.Select(x => new
            {
                x.Id,
                x.OrganizationId,
                x.Kind,
                data = JsonSerializer.Deserialize<JsonElement>(x.DataJson),
                x.ReadAt,
                x.CreatedAt,
            }),
        });
    }

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> Read(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        await db.Notifications.Where(x => x.Id == id && x.UserId == userId && x.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReadAt, DateTime.UtcNow), ct);
        return NoContent();
    }
}
