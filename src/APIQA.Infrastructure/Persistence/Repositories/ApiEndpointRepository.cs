using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace APIQA.Infrastructure.Persistence.Repositories;

public class ApiEndpointRepository : Repository<ApiEndpoint>, IApiEndpointRepository
{
    public ApiEndpointRepository(APIQADbContext db) : base(db) { }

    public async Task<IReadOnlyList<ApiEndpoint>> ListByProjectAsync(Guid projectId, CancellationToken ct = default) =>
        await Set.AsNoTracking().Where(e => e.ProjectId == projectId).OrderBy(e => e.Name).ToListAsync(ct);
}
