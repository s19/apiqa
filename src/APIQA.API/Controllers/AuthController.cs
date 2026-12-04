using APIQA.API.Auth;
using APIQA.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace APIQA.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly TokenService _tokens;
    private readonly IUserProfileRepository _profiles;
    public AuthController(TokenService tokens, IUserProfileRepository profiles)
    {
        _tokens = tokens;
        _profiles = profiles;
    }

    public record LoginRequest(string Username, string Password);

    private static string First(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var issued = _tokens.Issue(req.Username, req.Password);
        if (issued is null)
            return Unauthorized(new { error = "invalid_credentials" });
        var profile = await _profiles.FindAsync(req.Username, HttpContext.RequestAborted);
        var fullRu = First(profile?.FullNameRu, issued.Value.DisplayName, req.Username);
        var fullKz = First(profile?.FullNameKz, fullRu);
        var shortRu = First(profile?.ShortNameRu, fullRu);
        var shortKz = First(profile?.ShortNameKz, shortRu);
        return Ok(new
        {
            token = issued.Value.Token,
            expiresAt = issued.Value.Expires,
            role = issued.Value.Role,
            displayName = fullRu,
            username = req.Username,
            fullNameRu = fullRu,
            fullNameKz = fullKz,
            shortNameRu = shortRu,
            shortNameKz = shortKz
        });
    }
}
