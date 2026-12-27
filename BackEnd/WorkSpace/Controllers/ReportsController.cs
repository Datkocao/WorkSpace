using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkSpace.Extensions;
using WorkSpace.Services;

namespace WorkSpace.Controllers;

[Authorize]
[Route("api/v1/organizations/{organizationId:guid}/projects/{projectId:guid}/report")]
public class ReportsController(ReportService reports) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(Guid organizationId, Guid projectId, CancellationToken ct) =>
        ToActionResult(await reports.GetAsync(User.GetUserId(), organizationId, projectId, ct));
}
