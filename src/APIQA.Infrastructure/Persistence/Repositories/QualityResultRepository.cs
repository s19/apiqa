using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace APIQA.Infrastructure.Persistence.Repositories;

public class QualityResultRepository : Repository<QualityResult>, IQualityResultRepository
{
    public QualityResultRepository(APIQADbContext db) : base(db) { }

    public async Task<IReadOnlyList<QualityResult>> ListByEndpointAsync(Guid endpointId, CancellationToken ct = default) =>
        await Set.AsNoTracking()
            .Where(r => r.ApiEndpointId == endpointId)
            .OrderByDescending(r => r.Timestamp)
            .ToListAsync(ct);

    public Task<QualityResult?> GetLatestAsync(Guid endpointId, CancellationToken ct = default) =>
        Set.AsNoTracking()
            .Where(r => r.ApiEndpointId == endpointId)
            .OrderByDescending(r => r.Timestamp)
            .FirstOrDefaultAsync(ct);
}
