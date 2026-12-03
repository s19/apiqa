using System.Text.Json;
using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Application.UseCases;
using APIQA.Domain.Entities;
using APIQA.Domain.Exceptions;

namespace APIQA.Application.Services;

public class AssessmentRunQueue
{
    private readonly System.Threading.Channels.Channel<Guid> _ch =
        System.Threading.Channels.Channel.CreateUnbounded<Guid>();

    public void Enqueue(Guid id) => _ch.Writer.TryWrite(id);
    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => _ch.Reader.ReadAllAsync(ct);
}

public class AssessmentRunService
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly IAssessmentRunRepository _runs;
    private readonly IProjectRepository _projects;
    private readonly ITargetAuthRepository _auth;
    private readonly ISecretProtector _secrets;
    private readonly IUnitOfWork _uow;
    private readonly EvaluateProjectUseCase _evaluate;
    private readonly AssessmentRunQueue _queue;

    public AssessmentRunService(
        IAssessmentRunRepository runs,
        IProjectRepository projects,
        ITargetAuthRepository auth,
        ISecretProtector secrets,
        IUnitOfWork uow,
        EvaluateProjectUseCase evaluate,
        AssessmentRunQueue queue)
    {
        _runs = runs;
        _projects = projects;
        _auth = auth;
        _secrets = secrets;
        _uow = uow;
        _evaluate = evaluate;
        _queue = queue;
    }

    public async Task<AssessmentRunDto> StartAsync(Guid projectId, StartRunRequest req, string trigger, CancellationToken ct, string? startedBy = null)
    {
        _ = await _projects.GetByIdAsync(projectId, ct) ?? throw new DomainException("проект не найден");
        if (await _runs.HasActiveAsync(projectId, ct))
            throw new PipelineException("проверка уже выполняется", 409, "ERROR");

        var gate = (await _projects.GetByIdAsync(projectId, ct))!.GateConfig;
        var run = new AssessmentRun
        {
            ProjectId = projectId,
            Status = RunStatuses.Queued,
            Threshold = gate?.PassThreshold ?? QualityGateConfig.DefaultPass,
            ThresholdIsDefault = gate is null,
            ThresholdSource = gate is null ? "default" : "project",
            Trigger = trigger,
            StartedBy = string.IsNullOrWhiteSpace(startedBy) ? null : startedBy.Trim(),
            FailOnWarn = req.FailOnWarn
        };
        await _runs.AddAsync(run, ct);
        await _uow.SaveChangesAsync(ct);
        _queue.Enqueue(run.Id);
        return Map(run);
    }

    public async Task ProcessAsync(Guid runId, CancellationToken ct)
    {
        var run = await _runs.GetAsync(runId, ct);
        if (run is null) return;
        run.Status = RunStatuses.Running;
        run.Progress = 5;
        await _uow.SaveChangesAsync(ct);
        try
        {
            var result = await _evaluate.ExecuteAsync(new EvaluateProjectRequest(
                run.ProjectId, null, null, null, null, null, null,
                IncludeSecurityScan: true, AllowUnsafeMethods: false, FailOnWarn: run.FailOnWarn,
                Trigger: run.Trigger), ct);
            run.Progress = 100;
            run.Status = RunStatuses.Completed;
            run.Score = result.OverallScore;
            run.Threshold = result.RecommendedScore;
            run.ThresholdSource = result.ThresholdSource;
            run.ThresholdIsDefault = result.ThresholdSource == "default";
            run.GateStatus = result.Status;
            run.Verdict = result.Verdict;
            run.GateReason = result.GateReason;
            run.BuildResult = result.BuildResult;
            run.Passed = result.Passed;
            run.SubScoresJson = result.Scores is null ? null : JsonSerializer.Serialize(result.Scores, Json);
            run.WarningsJson = JsonSerializer.Serialize(result.Warnings, Json);
            run.NotMeasuredJson = JsonSerializer.Serialize(result.NotMeasured ?? [], Json);
            run.EndpointsJson = JsonSerializer.Serialize(result.Endpoints, Json);
            run.FinishedAt = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            run.Status = RunStatuses.Failed;
            run.BuildResult = "ERROR";
            run.Error = ex.Message;
            run.FinishedAt = DateTime.UtcNow;
        }
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<AssessmentRunDto> GetAsync(Guid id, CancellationToken ct) =>
        Map(await _runs.GetAsync(id, ct) ?? throw new DomainException("прогон не найден"));

    public async Task<IReadOnlyList<AssessmentRunDto>> ListAsync(Guid projectId, CancellationToken ct) =>
        (await _runs.ListByProjectAsync(projectId, ct)).Select(Map).ToList();

    public async Task<TargetAuthDto> GetAuthAsync(Guid projectId, CancellationToken ct)
    {
        _ = await _projects.GetByIdAsync(projectId, ct) ?? throw new DomainException("проект не найден");
        var a = await _auth.GetByProjectAsync(projectId, ct);
        return a is null
            ? new TargetAuthDto(projectId, null, false, false, "", "username", "password", "token", "Authorization", "Bearer", null)
            : ToAuthDto(a);
    }

    public async Task<TargetAuthDto> UpsertAuthAsync(Guid projectId, TargetAuthRequest req, CancellationToken ct)
    {
        _ = await _projects.GetByIdAsync(projectId, ct) ?? throw new DomainException("проект не найден");
        var existing = await _auth.GetByProjectAsync(projectId, ct);
        var a = existing ?? new TargetAuth { ProjectId = projectId };
        a.Username = req.Username ?? a.Username;
        if (!string.IsNullOrWhiteSpace(req.Password)) a.PasswordProtected = _secrets.Protect(req.Password);
        if (!string.IsNullOrWhiteSpace(req.StaticToken)) a.StaticTokenProtected = _secrets.Protect(req.StaticToken);
        a.LoginPath = req.LoginPath ?? a.LoginPath;
        a.UsernameField = req.UsernameField ?? a.UsernameField;
        a.PasswordField = req.PasswordField ?? a.PasswordField;
        a.TokenField = req.TokenField ?? a.TokenField;
        a.TokenHeader = req.TokenHeader ?? a.TokenHeader;
        a.TokenScheme = req.TokenScheme ?? a.TokenScheme;
        a.UpdatedAt = DateTime.UtcNow;
        if (existing is null) await _auth.AddAsync(a, ct);
        await _uow.SaveChangesAsync(ct);
        return ToAuthDto(a);
    }

    public async Task<OverviewDto> OverviewAsync(CancellationToken ct)
    {
        var projects = await _projects.ListAsync(ct);
        var rows = new List<OverviewProjectDto>();
        foreach (var p in projects)
        {
            var latest = await _runs.GetLatestAsync(p.Id, ct);
            var scored = latest?.Score is not null ? latest : await _runs.GetLatestScoredAsync(p.Id, ct);
            var th = p.GateConfig?.PassThreshold ?? QualityGateConfig.DefaultPass;
            rows.Add(new OverviewProjectDto(
                p.Id, p.Name,
                string.IsNullOrWhiteSpace(p.Environment) ? null : p.Environment,
                string.IsNullOrWhiteSpace(p.Team) ? null : p.Team,
                p.ApiEndpoints?.Count ?? 0, th, p.GateConfig is null,
                scored?.Score, scored?.Verdict ?? latest?.Verdict, latest?.FinishedAt ?? latest?.CreatedAt, latest?.Trigger, latest?.StartedBy,
                latest?.Status));
        }
        return new OverviewDto(QualityGateConfig.DefaultPass, rows);
    }

    public async Task DeleteAuthAsync(Guid projectId, CancellationToken ct)
    {
        var a = await _auth.GetByProjectAsync(projectId, ct);
        if (a is null) return;
        _auth.Remove(a);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<(EvaluateProjectResult Eval, AssessmentRunDto Run)> PipelineAssessAsync(PipelineAssessRequest req, CancellationToken ct, string? startedBy = null)
    {
        var result = await _evaluate.ExecuteAsync(new EvaluateProjectRequest(
            req.ProjectId, req.ProjectName, req.OpenApiUrl, req.BaseUrl,
            req.Auth?.Username, req.Auth?.Password, req.Metrics,
            req.IncludeSecurityScan, req.Options?.AllowUnsafeMethods ?? false, req.FailOnWarn,
            req.Options?.CpuUsage, req.Options?.MemoryUsage, req.Auth?.Token, "pipeline", req.Auth?.LoginPath), ct);

        var run = new AssessmentRun
        {
            ProjectId = result.ProjectId,
            Status = RunStatuses.Completed,
            Progress = 100,
            Score = result.OverallScore,
            Threshold = result.RecommendedScore,
            ThresholdIsDefault = result.ThresholdSource == "default",
            ThresholdSource = result.ThresholdSource,
            GateStatus = result.Status,
            Verdict = result.Verdict,
            GateReason = result.GateReason,
            BuildResult = result.BuildResult,
            Passed = result.Passed,
            SubScoresJson = result.Scores is null ? null : JsonSerializer.Serialize(result.Scores, Json),
            WarningsJson = JsonSerializer.Serialize(result.Warnings, Json),
            NotMeasuredJson = JsonSerializer.Serialize(result.NotMeasured ?? [], Json),
            EndpointsJson = JsonSerializer.Serialize(result.Endpoints, Json),
            Trigger = "pipeline",
            StartedBy = string.IsNullOrWhiteSpace(startedBy) ? null : startedBy.Trim(),
            FailOnWarn = req.FailOnWarn,
            FinishedAt = DateTime.UtcNow
        };
        await _runs.AddAsync(run, ct);
        await _uow.SaveChangesAsync(ct);
        return (result, Map(run));
    }

    public static AssessmentRunDto Map(AssessmentRun r) => new(
        r.Id, r.ProjectId, r.Status, r.Progress, r.Score, r.Threshold, r.ThresholdIsDefault,
        r.ThresholdSource, r.GateStatus, r.Verdict, r.GateReason, r.BuildResult, r.Passed,
        Parse<SubScores>(r.SubScoresJson), Parse<List<string>>(r.WarningsJson),
        Parse<List<string>>(r.NotMeasuredJson), Parse<List<DiscoveredOperationDto>>(r.EndpointsJson),
        r.Trigger, r.Error, r.CreatedAt, r.FinishedAt);

    private static T? Parse<T>(string? json) where T : class =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<T>(json, Json);

    private static TargetAuthDto ToAuthDto(TargetAuth a) => new(
        a.ProjectId, a.Username,
        !string.IsNullOrEmpty(a.PasswordProtected),
        !string.IsNullOrEmpty(a.StaticTokenProtected),
        a.LoginPath, a.UsernameField, a.PasswordField, a.TokenField, a.TokenHeader, a.TokenScheme, a.UpdatedAt);
}
