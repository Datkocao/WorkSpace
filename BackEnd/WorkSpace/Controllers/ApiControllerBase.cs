using Microsoft.AspNetCore.Mvc;
using WorkSpace.Services;

namespace WorkSpace.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected IActionResult ToActionResult<T>(ServiceResult<T> result, int successStatus = StatusCodes.Status200OK)
    {
        if (result.Error is null)
        {
            return StatusCode(successStatus, result.Value);
        }

        var status = result.Error switch
        {
            ServiceError.Validation => StatusCodes.Status400BadRequest,
            ServiceError.Unauthorized => StatusCodes.Status401Unauthorized,
            ServiceError.Forbidden => StatusCodes.Status403Forbidden,
            ServiceError.NotFound => StatusCodes.Status404NotFound,
            ServiceError.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status503ServiceUnavailable,
        };

        return StatusCode(status, new { message = result.Message });
    }
}
