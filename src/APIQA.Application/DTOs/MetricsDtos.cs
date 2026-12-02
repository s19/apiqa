namespace APIQA.Application.DTOs;

public record PrometheusMetricsDto(
    Guid EndpointId,
    DateTime From,
    DateTime To,
    IReadOnlyList<MetricSampleDto> Samples,
    string? Source);

public record MetricSampleDto(string Name, double Value, DateTime Timestamp, IReadOnlyDictionary<string, string>? Labels);

public record TraceDto(
    string TraceId,
    string Operation,
    double DurationMs,
    bool Success,
    DateTime StartTime);
