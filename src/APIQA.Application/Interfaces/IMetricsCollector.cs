using APIQA.Application.DTOs;

namespace APIQA.Application.Interfaces;

public interface IMetricsCollector
{
    Task<PrometheusMetricsDto> GetPrometheusAsync(Guid endpointId, DateTime from, DateTime to, CancellationToken ct = default);
    Task<IReadOnlyList<TraceDto>> GetTracesAsync(Guid endpointId, DateTime from, DateTime to, CancellationToken ct = default);
}
