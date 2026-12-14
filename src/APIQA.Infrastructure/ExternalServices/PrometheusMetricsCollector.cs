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

    public async Task<(double? P99Ms, double? ErrorRate)> QueryQualityAsync(CancellationToken ct = default)
    {
        var baseUrl = _cfg["Prometheus:BaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            return (null, null);
        try
        {
            var p99 = await Scalar(baseUrl, "histogram_quantile(0.99, sum by (le) (rate(http_request_duration_seconds_bucket[5m])))", ct)
                   ?? await Scalar(baseUrl, "histogram_quantile(0.99, sum by (le) (rate(http_server_request_duration_seconds_bucket[5m])))", ct);
            var errors = await Scalar(baseUrl, "sum(rate(http_requests_total{status=~\"5..\"}[5m])) / sum(rate(http_requests_total[5m]))", ct);
            double? p99Ms = p99 is > 0 and < 1000 ? p99 * 1000 : p99;
            if (p99Ms is null or < 0 or double.NaN) p99Ms = null;
            if (errors is null or < 0 or > 1 or double.NaN) errors = null;
            return (p99Ms, errors);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Prometheus quality query failed");
            return (null, null);
        }
    }

    private async Task<double?> Scalar(string baseUrl, string query, CancellationToken ct)
    {
        var client = _http.CreateClient();
        var url = $"{baseUrl.TrimEnd('/')}/api/v1/query?query={Uri.EscapeDataString(query)}";
        var json = await client.GetStringAsync(url, ct);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("result", out var result) ||
            result.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var item in result.EnumerateArray())
        {
            if (!item.TryGetProperty("value", out var pair) || pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() < 2)
                continue;
            var text = pair[1].GetString();
            if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number)
                && !double.IsNaN(number) && !double.IsInfinity(number))
                return number;
        }
        return null;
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
