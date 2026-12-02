using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace APIQA.API.Auth;

public class ApiKeyAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "ApiKey";
    public const string HeaderName = "X-Api-Key";

    private readonly ApiKeyAuthOptions _opt;
    private readonly List<(ApiKeyEntry Entry, byte[] Hash)> _keys;

    public ApiKeyAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        ApiKeyAuthOptions opt) : base(options, logger, encoder)
    {
        _opt = opt;
        _keys = opt.Keys
            .Where(k => !string.IsNullOrWhiteSpace(k.Key))
            .Select(k => (k, SHA256.HashData(Encoding.UTF8.GetBytes(k.Key))))
            .ToList();
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!_opt.Enabled)
            return Task.FromResult(AuthenticateResult.NoResult());

        var provided = Request.Headers[HeaderName].FirstOrDefault();
        if (string.IsNullOrEmpty(provided))
            return Task.FromResult(AuthenticateResult.NoResult());

        var h = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        ApiKeyEntry? match = null;
        foreach (var (entry, hash) in _keys)
            if (CryptographicOperations.FixedTimeEquals(h, hash)) match = entry;

        if (match is null)
            return Task.FromResult(AuthenticateResult.Fail("invalid api key"));

        var role = NormalizeRole(match.Role);
        var claims = new[]
        {
            new Claim(ClaimTypes.Name, match.Name),
            new Claim(ClaimTypes.Role, role)
        };
        var identity = new ClaimsIdentity(claims, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }

    private static string NormalizeRole(string role) => role.ToLowerInvariant() switch
    {
        "ci" => "ci",
        "admin" => "admin",
        "operator" => "operator",
        _ => "viewer"
    };
}
