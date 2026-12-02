using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace APIQA.Infrastructure.Persistence.Repositories;

public class SecurityScanRepository : Repository<SecurityScanResult>, ISecurityScanRepository
{
    public SecurityScanRepository(APIQADbContext db) : base(db) { }

    public async Task<IReadOnlyList<SecurityScanResult>> ListByEndpointAsync(Guid endpointId, CancellationToken ct = default) =>
        await Set.AsNoTracking()
            .Where(s => s.ApiEndpointId == endpointId)
            .OrderByDescending(s => s.ScanDate)
            .ToListAsync(ct);

    public Task<SecurityScanResult?> GetLatestAsync(Guid endpointId, CancellationToken ct = default) =>
        Set.AsNoTracking()
            .Where(s => s.ApiEndpointId == endpointId)
            .OrderByDescending(s => s.ScanDate)
            .FirstOrDefaultAsync(ct);

    public Task<SecurityScanResult?> GetWithAlertsAsync(Guid id, CancellationToken ct = default) =>
        Set.Include(s => s.Alerts).FirstOrDefaultAsync(s => s.Id == id, ct);
}
