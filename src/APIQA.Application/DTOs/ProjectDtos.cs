using APIQA.Domain.Entities;

namespace APIQA.Application.DTOs;

public record ProjectDto(
    Guid Id,
    string Name,
    string Description,
    string? Environment,
    string? Team,
    string? BaseUrl,
    string? SecondBaseUrl,
    bool AllowHttp,
    string? OpenApiUrl,
    int EndpointCount,
    bool HasGateConfig,
    Guid? QualityScoreId,
    Guid? QualityThresholdId,
    string? SourceLocation,
    string? LocalSourcePath,
    string SshLinuxCommand,
    string SshWindowsCommand,
    string? TargetServer,
    string? ServerMemory,
    string? ServerRam,
    string? ServerOs,
    string? TestIin,
    string? SshHost,
    string? SshUsername,
    bool HasSshPassword,
    string? GitlabUsername,
    bool HasGitlabPassword,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record CreateProjectRequest(
    string? Name,
    string? Description,
    string? Environment,
    string? Team,
    string? BaseUrl,
    string? OpenApiUrl,
    double? PassThreshold,
    Guid? QualityThresholdId = null,
    string? SourceLocation = null,
    string? SshHost = null,
    string? SshUsername = null,
    string? SshPassword = null,
    string? TargetServer = null,
    string? ServerMemory = null,
    string? ServerRam = null,
    string? ServerOs = null,
    string? TestIin = null,
    string? SecondBaseUrl = null,
    bool AllowHttp = false,
    string? GitlabUsername = null,
    string? GitlabPassword = null,
    string? LocalSourcePath = null);
public record UpdateProjectRequest(
    string? Name,
    string? Description,
    string? Environment,
    string? Team,
    string? BaseUrl,
    string? OpenApiUrl,
    string? SourceLocation,
    string? TargetServer = null,
    string? ServerMemory = null,
    string? ServerRam = null,
    string? ServerOs = null,
    string? TestIin = null,
    string? SshHost = null,
    string? SshUsername = null,
    string? SshPassword = null,
    string? SecondBaseUrl = null,
    bool? AllowHttp = null,
    string? GitlabUsername = null,
    string? GitlabPassword = null,
    string? LocalSourcePath = null);

public record SshCommandsRequest(string? LinuxCommand, string? WindowsCommand);

public record ScoreWeightsDto(
    double Performance,
    double Reliability,
    double Scalability,
    double Functional,
    double Security,
    double Compatibility,
    double Documentation,
    double Portability)
{
    public static ScoreWeightsDto Defaults { get; } = From(QualityGateConfig.Defaults(Guid.Empty));

    public static ScoreWeightsDto From(QualityGateConfig c) => new(
        c.WeightPerf, c.WeightRel, c.WeightScal, c.WeightFunc,
        c.WeightSec, c.WeightComp, c.WeightDoc, c.WeightPort);

    public void ApplyTo(QualityGateConfig c)
    {
        c.WeightPerf = Performance;
        c.WeightRel = Reliability;
        c.WeightScal = Scalability;
        c.WeightFunc = Functional;
        c.WeightSec = Security;
        c.WeightComp = Compatibility;
        c.WeightDoc = Documentation;
        c.WeightPort = Portability;
    }
}

public record GateConfigRequest(
    double? PassThreshold,
    double? WarnThreshold,
    double? MinSecurityScore,
    int? SlaP95Ms,
    int? SlaP50Ms,
    int? TargetRps,
    ScoreWeightsDto? Weights = null);

public record GateConfigDto(
    Guid ProjectId,
    double PassThreshold,
    double WarnThreshold,
    double MinSecurityScore,
    int SlaP95Ms,
    int SlaP50Ms,
    int TargetRps,
    bool IsDefault,
    DateTime? UpdatedAt,
    ScoreWeightsDto Weights);

public record ProjectQualitySummary(
    Guid ProjectId,
    int TotalEndpoints,
    int ScoredEndpoints,
    double AverageScore,
    double RecommendedScore,
    double MinScore,
    double MaxScore,
    int PassCount,
    int WarnCount,
    int FailCount,
    string ProjectGate,
    string Verdict,
    IReadOnlyList<EndpointScoreSummary> EndpointSummaries,
    SubScores? AverageScores = null,
    double? GateSecurity = null);

public record EndpointScoreSummary(
    Guid EndpointId,
    string EndpointName,
    string Method,
    string Url,
    decimal Score,
    string Gate,
    DateTime MeasuredAt);

public record QualityScoreDto(Guid Id, string Name, ScoreWeightsDto Weights, DateTime UpdatedAt);
public record QualityScoreRequest(string? Name, ScoreWeightsDto? Weights);
public record AssignQualityScoreRequest(Guid? QualityScoreId);

public record QualityThresholdDto(
    Guid Id,
    string Name,
    double PassThreshold,
    double WarnThreshold,
    double MinSecurityScore,
    int SlaP95Ms,
    int SlaP50Ms,
    int TargetRps,
    DateTime UpdatedAt);

public record QualityThresholdRequest(
    string? Name,
    double? PassThreshold,
    double? WarnThreshold,
    double? MinSecurityScore,
    int? SlaP95Ms,
    int? SlaP50Ms,
    int? TargetRps);

public record AssignQualityThresholdRequest(Guid? QualityThresholdId);
