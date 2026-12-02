using System.Security.Claims;

namespace APIQA.API.Auth;

public static class ClaimsPrincipalExtensions
{
    public static string? ActorName(this ClaimsPrincipal user) =>
        user.FindFirst(ClaimTypes.Name)?.Value
        ?? user.FindFirst("unique_name")?.Value
        ?? user.FindFirst("name")?.Value
        ?? user.FindFirst(ClaimTypes.Email)?.Value
        ?? user.FindFirst("email")?.Value
        ?? user.FindFirst("sub")?.Value;
}
