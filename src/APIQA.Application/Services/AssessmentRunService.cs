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

public sealed class RunCancellationRegistry
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, CancellationTokenSource> _tokens = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> _requested = new();

    public void Request(Guid runId)
    {
        _requested[runId] = 1;
        if (_tokens.TryGetValue(runId, out var cts))
        {
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }

    public bool IsRequested(Guid runId) => _requested.ContainsKey(runId);

    public CancellationTokenSource Track(Guid runId, CancellationToken host)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(host);
        _tokens[runId] = cts;
        if (_requested.ContainsKey(runId))
            cts.Cancel();
        return cts;
    }

    public void Release(Guid runId)
    {
        _tokens.TryRemove(runId, out _);
        _requested.TryRemove(runId, out _);
    }
}

public class AssessmentRunService
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly IAssessmentRunRepository _runs;
    private readonly IResponseLogRepository _logs;
    private readonly IUserProfileRepository _profiles;
    private readonly IProjectRepository _projects;
    private readonly ITargetAuthRepository _auth;
    private readonly ISecretProtector _secrets;
    private readonly IUnitOfWork _uow;
    private readonly EvaluateProjectUseCase _evaluate;
    private readonly AssessmentRunQueue _queue;
    private readonly RunCancellationRegistry _cancel;

    public AssessmentRunService(
        IAssessmentRunRepository runs,
        IResponseLogRepository logs,
        IUserProfileRepository profiles,
        IProjectRepository projects,
        ITargetAuthRepository auth,
        ISecretProtector secrets,
        IUnitOfWork uow,
        EvaluateProjectUseCase evaluate,
        AssessmentRunQueue queue,
        RunCancellationRegistry cancel)
    {
        _runs = runs;
        _logs = logs;
        _profiles = profiles;
        _projects = projects;
        _auth = auth;
        _secrets = secrets;
        _uow = uow;
        _evaluate = evaluate;
        _queue = queue;
        _cancel = cancel;
    }

    public async Task<AssessmentRunDto> StartAsync(Guid projectId, StartRunRequest req, string trigger, CancellationToken ct, string? startedBy = null)
    {
        _ = await _projects.GetByIdAsync(projectId, ct) ?? throw new DomainException("проект не найден");
        if (await _runs.HasActiveAsync(projectId, ct))
            throw new PipelineException("проверка уже выполняется", 409, "ERROR");

        var project = (await _projects.GetByIdAsync(projectId, ct))!;
        var gate = project.GateConfig ?? QualityGateConfig.UnsavedFor(project.Environment);
        var run = new AssessmentRun
        {
            ProjectId = projectId,
            Status = RunStatuses.Queued,
            Threshold = gate.PassThreshold,
            ThresholdIsDefault = project.GateConfig is null,
            ThresholdSource = project.GateConfig is null ? "default" : "project",
            Trigger = trigger,
            StartedBy = string.IsNullOrWhiteSpace(startedBy) ? null : startedBy.Trim(),
            FailOnWarn = req.FailOnWarn
        };
        await _runs.AddAsync(run, ct);
        await _uow.SaveChangesAsync(ct);
        _queue.Enqueue(run.Id);
        var profiles = await _profiles.ListAsync(ct);
        var number = await _runs.CountUpToAsync(projectId, run.CreatedAt, ct);
        return Map(run, MatchProfile(profiles, run.StartedBy), number);
    }

    public async Task ProcessAsync(Guid runId, CancellationToken ct)
    {
        var run = await _runs.GetAsync(runId, CancellationToken.None);
        if (run is null || run.Status is RunStatuses.Cancelled or RunStatuses.Completed or RunStatuses.Incompleted or RunStatuses.Failed)
            return;
        if (_cancel.IsRequested(runId))
        {
            MarkCancelled(run);
            await _uow.SaveChangesAsync(CancellationToken.None);
            return;
        }
        run.Status = RunStatuses.Running;
        run.Progress = 5;
        await _uow.SaveChangesAsync(CancellationToken.None);
        try
        {
            var result = await _evaluate.ExecuteAsync(new EvaluateProjectRequest(
                run.ProjectId, null, null, null, null, null, null,
                IncludeSecurityScan: true, AllowUnsafeMethods: false, FailOnWarn: run.FailOnWarn,
                Trigger: run.Trigger), ct);
            run.Progress = 100;
            run.Status = result.Verdict == "incompleted" ? RunStatuses.Incompleted : RunStatuses.Completed;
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
        catch (OperationCanceledException) when (_cancel.IsRequested(run.Id))
        {
            MarkCancelled(run);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            run.Status = RunStatuses.Failed;
            run.BuildResult = "ERROR";
            var logged = ex as DomainException;
            run.Error = ex.Message;
            run.ResponseLog = string.IsNullOrWhiteSpace(logged?.Log) ? null : logged.Log;
            run.FinishedAt = DateTime.UtcNow;
            await _logs.AddAsync(new ResponseLog
            {
                ProjectId = run.ProjectId,
                RunId = run.Id,
                Message = ex.Message,
                Body = run.ResponseLog
            }, ct);
        }
        await _uow.SaveChangesAsync(CancellationToken.None);
    }

    public async Task<AssessmentRunDto> CancelAsync(Guid runId, CancellationToken ct)
    {
        var run = await _runs.GetAsync(runId, ct) ?? throw new DomainException("прогон не найден");
        if (run.Status is RunStatuses.Queued or RunStatuses.Running)
            _cancel.Request(run.Id);
        return await GetAsync(runId, ct);
    }

    private static void MarkCancelled(AssessmentRun run)
    {
        run.Status = RunStatuses.Cancelled;
        run.BuildResult = "CANCELLED";
        run.Error = null;
        run.Verdict = null;
        run.FinishedAt = DateTime.UtcNow;
    }

    public async Task<AssessmentRunDto> GetAsync(Guid id, CancellationToken ct)
    {
        var run = await _runs.GetAsync(id, ct) ?? throw new DomainException("прогон не найден");
        var profiles = await _profiles.ListAsync(ct);
        var number = await _runs.CountUpToAsync(run.ProjectId, run.CreatedAt, ct);
        return Map(run, MatchProfile(profiles, run.StartedBy), number);
    }

    public async Task<IReadOnlyList<AssessmentRunDto>> ListAsync(Guid projectId, CancellationToken ct, int? limit = null)
    {
        var runs = await _runs.ListByProjectAsync(projectId, limit ?? 50, ct);
        var total = await _runs.CountByProjectAsync(projectId, ct);
        var profiles = await _profiles.ListAsync(ct);
        return runs.Select((run, index) => Map(run, MatchProfile(profiles, run.StartedBy), total - index)).ToList();
    }

    public async Task<IReadOnlyList<ResponseLogDto>> ListLogsAsync(Guid projectId, CancellationToken ct)
    {
        _ = await _projects.GetByIdAsync(projectId, ct) ?? throw new DomainException("проект не найден");
        return (await _logs.ListByProjectAsync(projectId, 20, ct))
            .Select(x => new ResponseLogDto(x.Id, x.RunId, x.Message, x.Body, x.CreatedAt))
            .ToList();
    }

    public async Task DeleteLogAsync(Guid projectId, Guid logId, CancellationToken ct)
    {
        var log = await _logs.FindAsync(projectId, logId, ct) ?? throw new DomainException("лог не найден");
        if (log.RunId is Guid runId)
        {
            var run = await _runs.GetAsync(runId, ct);
            if (run is not null && run.ProjectId == projectId)
                run.ResponseLog = null;
        }
        _logs.Remove(log);
        await _uow.SaveChangesAsync(ct);
    }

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
        var profiles = await _profiles.ListAsync(ct);
        var rows = new List<OverviewProjectDto>();
        foreach (var p in projects)
        {
            var latest = await _runs.GetLatestAsync(p.Id, ct);
            var scored = latest?.Score is not null ? latest : await _runs.GetLatestScoredAsync(p.Id, ct);
            var th = (p.GateConfig ?? QualityGateConfig.UnsavedFor(p.Environment)).PassThreshold;
            var person = MatchProfile(profiles, latest?.StartedBy);
            var shortRu = person?.ShortNameRu;
            var shortKz = person?.ShortNameKz;
            rows.Add(new OverviewProjectDto(
                p.Id, p.Name,
                string.IsNullOrWhiteSpace(p.Environment) ? null : p.Environment,
                string.IsNullOrWhiteSpace(p.Team) ? null : p.Team,
                p.ApiEndpoints?.Count ?? 0, th, p.GateConfig is null,
                scored?.Score, scored?.Verdict ?? latest?.Verdict, latest?.FinishedAt ?? latest?.CreatedAt, LaunchMode(latest?.Trigger),
                shortRu ?? latest?.StartedBy,
                latest?.Status,
                shortRu, shortKz));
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
            req.Options?.CpuUsage, req.Options?.MemoryUsage, req.Auth?.Token, "automatically", req.Auth?.LoginPath), ct);

        var run = new AssessmentRun
        {
            ProjectId = result.ProjectId,
            Status = result.Verdict == "incompleted" ? RunStatuses.Incompleted : RunStatuses.Completed,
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
            Trigger = "automatically",
            StartedBy = string.IsNullOrWhiteSpace(startedBy) ? null : startedBy.Trim(),
            FailOnWarn = req.FailOnWarn,
            FinishedAt = DateTime.UtcNow
        };
        await _runs.AddAsync(run, ct);
        await _uow.SaveChangesAsync(ct);
        var profiles = await _profiles.ListAsync(ct);
        var number = await _runs.CountUpToAsync(run.ProjectId, run.CreatedAt, ct);
        return (result, Map(run, MatchProfile(profiles, run.StartedBy), number));
    }

    private static string LaunchMode(string? trigger) => trigger switch
    {
        "pipeline" or "automatically" => "automatically",
        _ => "manually"
    };

    private static UserProfile? MatchProfile(IReadOnlyList<UserProfile> profiles, string? startedBy)
    {
        if (string.IsNullOrWhiteSpace(startedBy)) return null;
        return profiles.FirstOrDefault(p =>
            string.Equals(p.Username, startedBy, StringComparison.OrdinalIgnoreCase)
            || string.Equals(p.FullNameRu, startedBy, StringComparison.OrdinalIgnoreCase)
            || string.Equals(p.FullNameKz, startedBy, StringComparison.OrdinalIgnoreCase)
            || string.Equals(p.ShortNameRu, startedBy, StringComparison.OrdinalIgnoreCase)
            || string.Equals(p.ShortNameKz, startedBy, StringComparison.OrdinalIgnoreCase));
    }

    public static AssessmentRunDto Map(AssessmentRun r, UserProfile? person = null, int testNumber = 0) => new(
        r.Id, r.ProjectId, r.Status, r.Progress, r.Score, r.Threshold, r.ThresholdIsDefault,
        r.ThresholdSource, r.GateStatus, r.Verdict, r.GateReason, r.BuildResult, r.Passed,
        Parse<SubScores>(r.SubScoresJson), Parse<List<string>>(r.WarningsJson),
        Parse<List<string>>(r.NotMeasuredJson), Parse<List<DiscoveredOperationDto>>(r.EndpointsJson),
        LaunchMode(r.Trigger), r.Error, r.CreatedAt, r.FinishedAt, r.ResponseLog,
        r.StartedBy, person?.ShortNameRu, person?.ShortNameKz, testNumber);

    private static T? Parse<T>(string? json) where T : class =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<T>(json, Json);

    private static TargetAuthDto ToAuthDto(TargetAuth a) => new(
        a.ProjectId, a.Username,
        !string.IsNullOrEmpty(a.PasswordProtected),
        !string.IsNullOrEmpty(a.StaticTokenProtected),
        a.LoginPath, a.UsernameField, a.PasswordField, a.TokenField, a.TokenHeader, a.TokenScheme, a.UpdatedAt);
}
