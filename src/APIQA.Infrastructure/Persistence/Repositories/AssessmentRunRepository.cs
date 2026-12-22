using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace APIQA.Infrastructure.Persistence.Repositories;

public class AssessmentRunRepository : IAssessmentRunRepository
{
    private readonly APIQADbContext _db;
    public AssessmentRunRepository(APIQADbContext db) => _db = db;

    public async Task AddAsync(AssessmentRun run, CancellationToken ct = default) =>
        await _db.AssessmentRuns.AddAsync(run, ct);

    public Task<AssessmentRun?> GetAsync(Guid id, CancellationToken ct = default) =>
        _db.AssessmentRuns.FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task<IReadOnlyList<AssessmentRun>> ListByProjectAsync(Guid projectId, int take = 50, CancellationToken ct = default) =>
        await _db.AssessmentRuns.AsNoTracking()
            .Where(x => x.ProjectId == projectId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(Math.Clamp(take, 1, 500))
            .ToListAsync(ct);

    public Task<int> CountByProjectAsync(Guid projectId, CancellationToken ct = default) =>
        _db.AssessmentRuns.CountAsync(x => x.ProjectId == projectId, ct);

    public Task<int> CountUpToAsync(Guid projectId, DateTime createdAt, CancellationToken ct = default) =>
        _db.AssessmentRuns.CountAsync(x => x.ProjectId == projectId && x.CreatedAt <= createdAt, ct);

    public Task<AssessmentRun?> GetLatestAsync(Guid projectId, CancellationToken ct = default) =>
        _db.AssessmentRuns.AsNoTracking()
            .Where(x => x.ProjectId == projectId)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);

    public Task<AssessmentRun?> GetLatestScoredAsync(Guid projectId, CancellationToken ct = default) =>
        _db.AssessmentRuns.AsNoTracking()
            .Where(x => x.ProjectId == projectId && x.Score != null)
            .OrderByDescending(x => x.FinishedAt ?? x.CreatedAt)
            .FirstOrDefaultAsync(ct);

    public Task<bool> HasActiveAsync(Guid projectId, CancellationToken ct = default) =>
        _db.AssessmentRuns.AnyAsync(x =>
            x.ProjectId == projectId &&
            (x.Status == RunStatuses.Queued || x.Status == RunStatuses.Running), ct);

    public async Task<IReadOnlyList<AssessmentRun>> ListActiveAsync(CancellationToken ct = default) =>
        await _db.AssessmentRuns
            .Where(x => x.Status == RunStatuses.Queued || x.Status == RunStatuses.Running)
            .ToListAsync(ct);

    public void Update(AssessmentRun run) => _db.AssessmentRuns.Update(run);
}
