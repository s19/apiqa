using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace APIQA.API.Auth;

public class TokenService
{
    private readonly JwtSettings _jwt;
    private readonly IReadOnlyList<UserEntry> _users;

    public TokenService(JwtSettings jwt, IReadOnlyList<UserEntry> users)
    {
        _jwt = jwt;
        _users = users;
    }

    public (string Token, DateTime Expires, string Role, string DisplayName)? Issue(string username, string password)
    {
        var user = _users.FirstOrDefault(u =>
            string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase) && u.Password == password);
        if (user is null) return null;

        var displayName = string.IsNullOrWhiteSpace(user.DisplayName) ? user.Username : user.DisplayName;
        var expires = DateTime.UtcNow.AddMinutes(_jwt.ExpiresMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Username),
            new Claim(ClaimTypes.Name, displayName),
            new Claim(ClaimTypes.Email, user.Username),
            new Claim(ClaimTypes.Role, user.Role)
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Key));
        var token = new JwtSecurityToken(
            _jwt.Issuer, _jwt.Audience, claims, expires: expires,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), expires, user.Role, displayName);
    }
}
