using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace APIQA.Infrastructure.Persistence.Repositories;

public class ResponseLogRepository : IResponseLogRepository
{
    private readonly APIQADbContext _db;
    public ResponseLogRepository(APIQADbContext db) => _db = db;

    public async Task AddAsync(ResponseLog log, CancellationToken ct = default) =>
        await _db.ResponseLogs.AddAsync(log, ct);

    public Task<ResponseLog?> FindAsync(Guid projectId, Guid id, CancellationToken ct = default) =>
        _db.ResponseLogs.FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId, ct);

    public void Remove(ResponseLog log) => _db.ResponseLogs.Remove(log);

    public async Task<IReadOnlyList<ResponseLog>> ListByProjectAsync(Guid projectId, int take, CancellationToken ct = default) =>
        await _db.ResponseLogs.AsNoTracking()
            .Where(x => x.ProjectId == projectId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(ct);
}
