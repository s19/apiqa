using APIQA.Domain.Entities;

namespace APIQA.Application.Interfaces;

public interface ISecurityScanner
{
    Task<SecurityScanResult> RunScanAsync(string apiName, string targetUrl, CancellationToken ct = default);
}
