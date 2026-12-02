using APIQA.Domain.Entities;

namespace APIQA.Application.Interfaces;

public interface ITargetAuthRepository
{
    Task<TargetAuth?> GetByProjectAsync(Guid projectId, CancellationToken ct = default);
    Task AddAsync(TargetAuth auth, CancellationToken ct = default);
    void Remove(TargetAuth auth);
}
