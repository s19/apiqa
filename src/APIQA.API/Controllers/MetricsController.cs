using APIQA.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace APIQA.API.Controllers;

[ApiController]
[Authorize]
public class MetricsController : ControllerBase
{
    private readonly IMetricsCollector _metrics;
    private readonly IApiEndpointRepository _endpoints;

    public MetricsController(IMetricsCollector metrics, IApiEndpointRepository endpoints)
    {
        _metrics = metrics;
        _endpoints = endpoints;
    }

    [HttpGet("/api/metrics/prometheus/{endpointId:guid}")]
    public async Task<IActionResult> Prometheus(Guid endpointId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        if (await _endpoints.GetByIdAsync(endpointId, ct) is null) return NotFound();
        var f = from ?? DateTime.UtcNow.AddHours(-1);
        var t = to ?? DateTime.UtcNow;
        return Ok(await _metrics.GetPrometheusAsync(endpointId, f, t, ct));
    }

    [HttpGet("/api/metrics/opentelemetry/{endpointId:guid}")]
    public async Task<IActionResult> Traces(Guid endpointId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        if (await _endpoints.GetByIdAsync(endpointId, ct) is null) return NotFound();
        var f = from ?? DateTime.UtcNow.AddHours(-1);
        var t = to ?? DateTime.UtcNow;
        return Ok(await _metrics.GetTracesAsync(endpointId, f, t, ct));
    }
}
