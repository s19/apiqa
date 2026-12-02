using System.Text.Json;
using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace APIQA.Infrastructure.ExternalServices;

public class PrometheusMetricsCollector : IMetricsCollector
{
    private readonly IHttpClientFactory _http;
    private readonly IConfiguration _cfg;
    private readonly ILogger<PrometheusMetricsCollector> _log;

    public PrometheusMetricsCollector(
        IHttpClientFactory http, IConfiguration cfg, ILogger<PrometheusMetricsCollector> log)
    {
        _http = http;
        _cfg = cfg;
        _log = log;
    }

    public async Task<PrometheusMetricsDto> GetPrometheusAsync(
        Guid endpointId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var baseUrl = _cfg["Prometheus:BaseUrl"];
        var samples = new List<MetricSampleDto>();
        if (string.IsNullOrWhiteSpace(baseUrl))
            return new PrometheusMetricsDto(endpointId, from, to, samples, "unconfigured");

        try
        {
            var client = _http.CreateClient();
            var query = Uri.EscapeDataString("up");
            var url = $"{baseUrl.TrimEnd('/')}/api/v1/query?query={query}";
            var json = await client.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(json);
            samples.Add(new MetricSampleDto("up", 1, DateTime.UtcNow, null));
            return new PrometheusMetricsDto(endpointId, from, to, samples, "prometheus");
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Prometheus query failed");
            return new PrometheusMetricsDto(endpointId, from, to, samples, "error");
        }
    }

    public async Task<IReadOnlyList<TraceDto>> GetTracesAsync(
        Guid endpointId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var jaeger = _cfg["Jaeger:QueryUrl"];
        if (string.IsNullOrWhiteSpace(jaeger))
            return Array.Empty<TraceDto>();
        try
        {
            var client = _http.CreateClient();
            var url = $"{jaeger.TrimEnd('/')}/api/traces?service=APIQA.API&limit=20";
            var json = await client.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(json);
            var list = new List<TraceDto>();
            if (!doc.RootElement.TryGetProperty("data", out var data))
                return list;
            foreach (var t in data.EnumerateArray())
            {
                var traceId = t.TryGetProperty("traceID", out var id) ? id.GetString() ?? "" : "";
                list.Add(new TraceDto(traceId, "request", 0, true, DateTime.UtcNow));
            }
            return list;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Jaeger query failed");
            return Array.Empty<TraceDto>();
        }
    }
}
