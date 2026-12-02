using APIQA.Domain.Entities;
using APIQA.Domain.Interfaces;

namespace APIQA.Application.Interfaces;

public interface IApiEndpointRepository : IRepository<ApiEndpoint>
{
    Task<IReadOnlyList<ApiEndpoint>> ListByProjectAsync(Guid projectId, CancellationToken ct = default);
}
