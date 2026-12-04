using System.Security.Claims;

namespace APIQA.API.Auth;

public static class ClaimsPrincipalExtensions
{
    public static string? ActorName(this ClaimsPrincipal user) =>
        user.FindFirst(ClaimTypes.Email)?.Value
        ?? user.FindFirst("email")?.Value
        ?? user.FindFirst("sub")?.Value
        ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value
        ?? user.FindFirst(ClaimTypes.Name)?.Value;
}
