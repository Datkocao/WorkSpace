using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using WorkSpace.Data;
using WorkSpace.Models;
using WorkSpace.Services;

namespace WorkSpace.Extensions;

/// <summary>Dự án Lưu trữ chỉ được xem: chặn mọi request không phải GET.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class BlockArchivedProjectAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (!HttpMethods.IsGet(http.Request.Method)
            && Guid.TryParse(http.Request.RouteValues["organizationId"]?.ToString(), out var organizationId)
            && Guid.TryParse(http.Request.RouteValues["projectId"]?.ToString(), out var projectId))
        {
            var db = http.RequestServices.GetRequiredService<AppDbContext>();
            var tasks = http.RequestServices.GetRequiredService<TaskService>();
            // Chỉ báo "lưu trữ" cho người xem được dự án; người ngoài vẫn nhận 404 như cũ.
            if (await tasks.CanViewAsync(http.User.GetUserId(), organizationId, projectId, http.RequestAborted)
                && await db.Projects.AnyAsync(
                    x => x.Id == projectId && x.Status == ProjectStatus.Archived, http.RequestAborted))
            {
                context.Result = new ConflictObjectResult(new { message = "Dự án đã lưu trữ, chỉ được xem." });
                return;
            }
        }

        await next();
    }
}
