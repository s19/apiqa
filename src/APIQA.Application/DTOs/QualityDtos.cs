using System.Text.Json;

namespace APIQA.Application.DTOs;

public record PerfIn(double? ErrorRate, double? P95Ms, double? P50Ms, double? ActualRps, double? TtfbMs, double? P99Ms = null);
public record RelIn(double? Availability, double? ErrorRate, double? FaultTolerance, double? DataIntegrity, double? MttrMinutes, double? RunReliability = null);
public record ScalIn(double? ThroughputScaling, double? LatencyDegradation, double? CpuUsage, double? MemoryUsage);
public record FuncIn(double? Completeness, double? Correctness, double? ContractConformance, double? HttpCompliance, double? Idempotency);
public record SecIn(int? CountHigh, int? CountMedium, int? CountLow, int? CountInfo,
                    bool? AuthEnforcementFailed, bool? TlsDisabled, bool? SensitiveDataExposed,
                    int? HardcodedSecretsCount = null, int? TotalChecks = null, bool? AuthDeclared = null,
                    bool? SecretsCheckFailed = null, bool? ZapFailed = null);
public record CompIn(double? Interoperability, double? BackwardCompatibility, double? OpenApiCompliance, double? ContentNegotiation);
public record DocIn(double? OpenApiCoverage, double? SchemaCompleteness, double? ErrorCodesCoverage, double? ChangelogPresence, double? ReadmePresence);
public record PortIn(double? Adaptability, double? Installability, double? Replaceability, int? HardcodedSecretsCount, int? TotalChecks);

public record AssessmentMetrics(
    PerfIn? Perf, RelIn? Rel, ScalIn? Scal, FuncIn? Func, SecIn? Sec,
    CompIn? Comp, DocIn? Doc, PortIn? Port);

public record AssessmentOptionsRequest(
    bool IncludePerformanceTest = false,
    bool IncludeSecurityScan = false,
    string LoadTestDuration = "30s",
    int VirtualUsers = 50,
    AssessmentMetrics? Metrics = null,
    IReadOnlyList<string>? Warnings = null,
    JsonElement Extras = default);

public sealed class QualityMetricsSnapshot
{
    public Dictionary<string, double> Details { get; set; } = new();
    public AssessmentMetrics? Metrics { get; set; }
    public List<string> Warnings { get; set; } = new();
    public object? Extras { get; set; }
}

public record SubScores(
    double Performance,
    double Reliability,
    double Scalability,
    double Functional,
    double Security,
    double Compatibility,
    double Documentation,
    double Portability);

public record EvaluateProjectRequest(
    Guid? ProjectId,
    string? ProjectName,
    string? OpenApiUrl,
    string? BaseUrl,
    string? TargetUsername,
    string? TargetPassword,
    AssessmentMetrics? Metrics,
    bool IncludeSecurityScan = false,
    bool AllowUnsafeMethods = false,
    bool FailOnWarn = true,
    double? CpuUsage = null,
    double? MemoryUsage = null,
    string? BearerToken = null,
    string? Trigger = "manually",
    string? LoginPath = null);

public record PipelineEvaluateRequest(
    string? Username,
    string? Password,
    Guid? ProjectId,
    string? ProjectName,
    string? OpenApiUrl,
    string? BaseUrl,
    string? TargetUsername,
    string? TargetPassword,
    AssessmentMetrics? Metrics,
    bool IncludeSecurityScan = false);

public record DiscoverApisRequest(string? OpenApiUrl, string? BaseUrl, string? TargetUsername, string? TargetPassword);

public record DiscoveredOperationDto(string Name, string Method, string Url, string Description);

public record EvaluateProjectResult(
    Guid ProjectId,
    double OverallScore,
    double RecommendedScore,
    string Verdict,
    bool Passed,
    int EndpointCount,
    int TestedCount,
    SubScores? Scores,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<DiscoveredOperationDto> Endpoints,
    string ThresholdSource = "default",
    string? GateReason = null,
    string? BuildResult = null,
    string? Status = null,
    IReadOnlyList<string>? NotMeasured = null,
    int EndpointsSkipped = 0);

public record QualityResultDto(
    Guid Id,
    Guid EndpointId,
    Guid ProjectId,
    decimal OverallScore,
    string Status,
    SubScores Scores,
    Dictionary<string, double> Details,
    AssessmentMetrics? Metrics,
    IReadOnlyList<string>? Warnings,
    object? Extras,
    string? Notes,
    DateTime MeasuredAt);
