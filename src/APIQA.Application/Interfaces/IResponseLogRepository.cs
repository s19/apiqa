using APIQA.Domain.Entities;

namespace APIQA.Application.Interfaces;

public interface IResponseLogRepository
{
    Task AddAsync(ResponseLog log, CancellationToken ct = default);
    Task<ResponseLog?> FindAsync(Guid projectId, Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<ResponseLog>> ListByProjectAsync(Guid projectId, int take, CancellationToken ct = default);
    void Remove(ResponseLog log);
}
