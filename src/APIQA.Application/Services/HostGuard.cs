using System.Net;
using System.Net.Sockets;
using APIQA.Application.Options;
using APIQA.Domain.Exceptions;

namespace APIQA.Application.Services;

public static class HostGuard
{
    public static void EnsureAllowed(string? url, AssessmentOptions opt)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            throw new ValidationException("URL должен быть абсолютным http/https.");
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            throw new ValidationException("Разрешены только http/https.");

        var host = uri.Host;
        if (IsBlocked(host))
            throw new PipelineException($"хост {host} заблокирован (link-local / metadata)", 422);

        var allow = opt.AllowedHosts ?? [];
        if (allow.Length == 0) return;
        if (!allow.Any(h => string.Equals(h, host, StringComparison.OrdinalIgnoreCase)))
            throw new PipelineException($"хост {host} не в Assessment:AllowedHosts", 422);
    }

    public static bool IsBlocked(string host)
    {
        if (host.StartsWith("169.254.", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(host, "metadata.google.internal", StringComparison.OrdinalIgnoreCase)) return true;
        if (!IPAddress.TryParse(host, out var ip))
        {
            try
            {
                var addrs = Dns.GetHostAddresses(host);
                return addrs.Any(IsBlockedIp);
            }
            catch
            {
                return false;
            }
        }
        return IsBlockedIp(ip);
    }

    private static bool IsBlockedIp(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) return IsBlockedIp(ip.MapToIPv4());
        if (ip.IsIPv6LinkLocal) return true;
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            if (b[0] == 169 && b[1] == 254) return true;
        }
        return false;
    }
}
