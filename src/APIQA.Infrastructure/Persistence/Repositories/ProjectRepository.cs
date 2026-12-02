using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace APIQA.Infrastructure.Persistence.Repositories;

public class ProjectRepository : Repository<Project>, IProjectRepository
{
    public ProjectRepository(APIQADbContext db) : base(db) { }

    public override async Task<IReadOnlyList<Project>> ListAsync(CancellationToken ct = default) =>
        await Set.AsNoTracking()
            .Include(p => p.ApiEndpoints)
            .Include(p => p.GateConfig)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);

    public override async Task<Project?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        await Set.Include(p => p.GateConfig).FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<Project?> GetByNameAsync(string name, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(p => p.Name == name, ct);

    public Task<Project?> GetWithEndpointsAsync(Guid id, CancellationToken ct = default) =>
        Set.Include(p => p.ApiEndpoints).Include(p => p.GateConfig)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<bool> NameExistsAsync(string name, Guid? excludeId = null, CancellationToken ct = default) =>
        Set.AnyAsync(p => p.Name == name && (excludeId == null || p.Id != excludeId), ct);

    public void RemoveGateConfig(QualityGateConfig config) => Db.QualityGateConfigs.Remove(config);
}
