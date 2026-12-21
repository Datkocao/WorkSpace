using Microsoft.AspNetCore.Mvc;
using WorkSpace.Data;

namespace WorkSpace.Controllers;

/// <summary>Kiểm tra API sống và kết nối được tới PostgreSQL.</summary>
[ApiController]
[Route("api/v1/health")]
public class HealthController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var databaseUp = await db.Database.CanConnectAsync(cancellationToken);

        if (databaseUp)
        {
            return Ok(new { status = "ok", database = "up" });
        }

        return StatusCode(StatusCodes.Status503ServiceUnavailable, new { status = "degraded", database = "down" });
    }
}
