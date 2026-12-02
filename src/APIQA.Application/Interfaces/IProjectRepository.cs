using APIQA.Domain.Entities;
using APIQA.Domain.Interfaces;

namespace APIQA.Application.Interfaces;

public interface IProjectRepository : IRepository<Project>
{
    Task<Project?> GetByNameAsync(string name, CancellationToken ct = default);
    Task<Project?> GetWithEndpointsAsync(Guid id, CancellationToken ct = default);
    Task<bool> NameExistsAsync(string name, Guid? excludeId = null, CancellationToken ct = default);
    void RemoveGateConfig(QualityGateConfig config);
}
