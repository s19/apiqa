using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace APIQA.Infrastructure.Persistence.Repositories;

public class TargetAuthRepository : ITargetAuthRepository
{
    private readonly APIQADbContext _db;
    public TargetAuthRepository(APIQADbContext db) => _db = db;

    public Task<TargetAuth?> GetByProjectAsync(Guid projectId, CancellationToken ct = default) =>
        _db.TargetAuths.FirstOrDefaultAsync(x => x.ProjectId == projectId, ct);

    public async Task AddAsync(TargetAuth auth, CancellationToken ct = default) =>
        await _db.TargetAuths.AddAsync(auth, ct);

    public void Remove(TargetAuth auth) => _db.TargetAuths.Remove(auth);
}
