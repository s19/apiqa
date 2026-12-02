using APIQA.Domain.Entities;
using APIQA.Domain.Interfaces;

namespace APIQA.Application.Interfaces;

public interface IQualityResultRepository : IRepository<QualityResult>
{
    Task<IReadOnlyList<QualityResult>> ListByEndpointAsync(Guid endpointId, CancellationToken ct = default);
    Task<QualityResult?> GetLatestAsync(Guid endpointId, CancellationToken ct = default);
}
