using APIQA.Application.DTOs;

namespace APIQA.Application.Interfaces;

public record DiscoveredOperation(
    string Name,
    string Method,
    string Url,
    string Description,
    bool Documented,
    bool Has2xxSchema,
    bool HasErrorResponses,
    bool RequiresSecurity = false);

public record DiscoveredSpec(
    IReadOnlyList<DiscoveredOperation> Operations,
    DocIn Documentation,
    IReadOnlyList<string> Warnings);

public record ProbeSample(int StatusCode, double DurationMs, bool Success, string? ContentType, string? Error, string? Body = null);

public record LatencyReading(double P50Ms, double P95Ms, double TtfbMs, ProbeSample Sample);

public interface IOpenApiDiscovery
{
    Task<DiscoveredSpec> DiscoverAsync(string openApiUrl, string? username, string? password, string? baseUrl, CancellationToken ct = default, string? bearerToken = null);
}

public interface IEndpointProbe
{
    Task<ProbeSample> ProbeAsync(string method, string url, string? username, string? password, CancellationToken ct = default, string? bearerToken = null, IReadOnlyDictionary<string, string>? headers = null, bool captureBody = false);

    Task<LatencyReading> MeasureLatencyAsync(string method, string url, string? username, string? password, int samples, CancellationToken ct = default, string? bearerToken = null);

    Task<double> MeasureRpsAsync(string method, string url, string? username, string? password, int requests, int concurrency, CancellationToken ct = default, string? bearerToken = null);
}

public interface ITargetLoginClient
{
    Task<string?> LoginAsync(string loginUrl, string username, string password, string usernameField, string passwordField, string tokenField, CancellationToken ct = default);
}
