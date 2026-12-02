using APIQA.Domain.Enums;
using APIQA.Domain.Exceptions;

namespace APIQA.Domain.Entities;

public class ApiEndpoint
{
    private static readonly HashSet<string> AllowedMethods =
        Enum.GetNames<HttpMethodType>().ToHashSet(StringComparer.OrdinalIgnoreCase);

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public string Method { get; set; } = "GET";
    public string Description { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Project? Project { get; set; }
    public List<QualityResult> QualityResults { get; set; } = new();
    public List<SecurityScanResult> SecurityScanResults { get; set; } = new();

    public string EffectiveUrl => Url;

    public static string NormalizeMethod(string? method)
    {
        var m = (method ?? "GET").Trim().ToUpperInvariant();
        if (!AllowedMethods.Contains(m))
            throw new ValidationException($"method должен быть одним из {string.Join('|', AllowedMethods)}.");
        return m;
    }

    public static void EnsureUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ValidationException("url должен быть абсолютным http/https адресом.");
        }
    }
}
