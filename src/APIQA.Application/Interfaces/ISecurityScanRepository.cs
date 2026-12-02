using APIQA.Domain.Entities;
using APIQA.Domain.Interfaces;

namespace APIQA.Application.Interfaces;

public interface ISecurityScanRepository : IRepository<SecurityScanResult>
{
    Task<IReadOnlyList<SecurityScanResult>> ListByEndpointAsync(Guid endpointId, CancellationToken ct = default);
    Task<SecurityScanResult?> GetLatestAsync(Guid endpointId, CancellationToken ct = default);
    Task<SecurityScanResult?> GetWithAlertsAsync(Guid id, CancellationToken ct = default);
}
