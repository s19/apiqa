using APIQA.API.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace APIQA.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly TokenService _tokens;
    public AuthController(TokenService tokens) => _tokens = tokens;

    public record LoginRequest(string Username, string Password);

    [AllowAnonymous]
    [HttpPost("login")]
    public IActionResult Login([FromBody] LoginRequest req)
    {
        var issued = _tokens.Issue(req.Username, req.Password);
        if (issued is null)
            return Unauthorized(new { error = "invalid_credentials" });
        return Ok(new
        {
            token = issued.Value.Token,
            expiresAt = issued.Value.Expires,
            role = issued.Value.Role,
            displayName = issued.Value.DisplayName,
            username = req.Username
        });
    }
}
