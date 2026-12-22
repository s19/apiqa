using APIQA.Domain.Entities;

namespace APIQA.Application.Interfaces;

public interface IAssessmentRunRepository
{
    Task AddAsync(AssessmentRun run, CancellationToken ct = default);
    Task<AssessmentRun?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AssessmentRun>> ListByProjectAsync(Guid projectId, int take = 50, CancellationToken ct = default);
    Task<int> CountByProjectAsync(Guid projectId, CancellationToken ct = default);
    Task<int> CountUpToAsync(Guid projectId, DateTime createdAt, CancellationToken ct = default);
    Task<AssessmentRun?> GetLatestAsync(Guid projectId, CancellationToken ct = default);
    Task<AssessmentRun?> GetLatestScoredAsync(Guid projectId, CancellationToken ct = default);
    Task<bool> HasActiveAsync(Guid projectId, CancellationToken ct = default);
    Task<IReadOnlyList<AssessmentRun>> ListActiveAsync(CancellationToken ct = default);
    void Update(AssessmentRun run);
}
