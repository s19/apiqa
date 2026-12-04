namespace APIQA.Application.DTOs;

public record TargetAuthRequest(
    string? Username,
    string? Password,
    string? StaticToken,
    string? LoginPath,
    string? UsernameField,
    string? PasswordField,
    string? TokenField,
    string? TokenHeader,
    string? TokenScheme);

public record TargetAuthDto(
    Guid ProjectId,
    string? Username,
    bool HasPassword,
    bool HasToken,
    string? LoginPath,
    string UsernameField,
    string PasswordField,
    string TokenField,
    string TokenHeader,
    string TokenScheme,
    DateTime? UpdatedAt);

public record PipelineAuthDto(
    string? Username,
    string? Password,
    string? Token,
    string? LoginPath,
    string? UsernameField,
    string? PasswordField,
    string? TokenField,
    string? TokenHeader,
    string? TokenScheme);

public record PipelineBuildDto(string? Job, string? Number, string? Commit);

public record PipelineOptionsDto(
    int? Requests,
    int? Concurrency,
    bool AllowUnsafeMethods = false,
    double? CpuUsage = null,
    double? MemoryUsage = null);

public record PipelineAssessRequest(
    Guid? ProjectId,
    string? ProjectName,
    string? BaseUrl,
    string? OpenApiUrl,
    PipelineAuthDto? Auth,
    PipelineOptionsDto? Options,
    PipelineBuildDto? Build,
    AssessmentMetrics? Metrics,
    bool FailOnWarn = true,
    bool IncludeSecurityScan = false);

public record StartRunRequest(bool FailOnWarn = true, bool IncludeSecurityScan = false, bool AllowUnsafeMethods = false);

public record AssessmentRunDto(
    Guid RunId,
    Guid ProjectId,
    string Status,
    int Progress,
    double? Score,
    double Threshold,
    bool ThresholdIsDefault,
    string ThresholdSource,
    string? GateStatus,
    string? Verdict,
    string? GateReason,
    string? BuildResult,
    bool Passed,
    SubScores? SubScores,
    IReadOnlyList<string>? Warnings,
    IReadOnlyList<string>? NotMeasured,
    IReadOnlyList<DiscoveredOperationDto>? Endpoints,
    string Trigger,
    string? Error,
    DateTime CreatedAt,
    DateTime? FinishedAt,
    string? Log,
    string? StartedBy,
    string? TesterShortRu,
    string? TesterShortKz,
    int TestNumber);

public record ResponseLogDto(
    Guid Id,
    Guid? RunId,
    string Message,
    string? Body,
    DateTime CreatedAt);

public record OverviewProjectDto(
    Guid Id,
    string Name,
    string? Environment,
    string? Team,
    int ApiCount,
    double Threshold,
    bool ThresholdIsDefault,
    double? Score,
    string? Verdict,
    DateTime? LastRunAt,
    string? Trigger,
    string? Author,
    string? RunStatus,
    string? AuthorShortRu,
    string? AuthorShortKz);

public record OverviewDto(double DefaultThreshold, IReadOnlyList<OverviewProjectDto> Projects);
