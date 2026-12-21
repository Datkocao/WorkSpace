using System.Security.Claims;

namespace WorkSpace.Extensions;

public static class ClaimsPrincipalExtensions
{
    /// <summary>Id người dùng trong claim sub. Chỉ gọi ở endpoint có [Authorize].</summary>
    public static Guid GetUserId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirst("sub")!.Value);
}
