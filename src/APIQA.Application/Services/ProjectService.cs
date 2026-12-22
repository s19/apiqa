using System.Text.Json;
using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using APIQA.Domain.Enums;
using APIQA.Domain.Exceptions;
using AutoMapper;

namespace APIQA.Application.Services;

public class ProjectService
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly IProjectRepository _projects;
    private readonly IApiEndpointRepository _endpoints;
    private readonly IQualityResultRepository _results;
    private readonly IAssessmentRunRepository _runs;
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ISecretProtector _secrets;

    public ProjectService(
        IProjectRepository projects,
        IApiEndpointRepository endpoints,
        IQualityResultRepository results,
        IAssessmentRunRepository runs,
        IUnitOfWork uow,
        IMapper mapper,
        ISecretProtector secrets)
    {
        _projects = projects;
        _endpoints = endpoints;
        _results = results;
        _runs = runs;
        _uow = uow;
        _mapper = mapper;
        _secrets = secrets;
    }

    public async Task<IReadOnlyList<ProjectDto>> ListAsync(CancellationToken ct = default)
    {
        var items = await _projects.ListAsync(ct);
        return items.Select(_mapper.Map<ProjectDto>).ToList();
    }

    public async Task<ProjectDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var p = await _projects.GetWithEndpointsAsync(id, ct) ?? throw new DomainException("проект не найден");
        return _mapper.Map<ProjectDto>(p);
    }

    public async Task<ProjectDto> UpdateAsync(Guid id, UpdateProjectRequest req, CancellationToken ct = default)
    {
        var p = await _projects.GetByIdAsync(id, ct) ?? throw new DomainException("проект не найден");
        var name = string.IsNullOrWhiteSpace(req.Name) ? p.Name : req.Name.Trim();
        if (await _projects.NameExistsAsync(name, id, ct))
            throw new ValidationException("Название проекта должно быть уникальным.");
        p.Rename(name, req.Description);
        if (req.Environment is not null) p.Environment = req.Environment;
        if (req.Team is not null) p.Team = req.Team;
        if (req.BaseUrl is not null) p.BaseUrl = req.BaseUrl;
        if (req.SecondBaseUrl is not null) p.SecondBaseUrl = req.SecondBaseUrl.Trim();
        if (req.AllowHttp is not null) p.AllowHttp = req.AllowHttp.Value;
        if (req.OpenApiUrl is not null) p.OpenApiUrl = req.OpenApiUrl;
        if (req.SourceLocation is not null) p.SourceLocation = req.SourceLocation;
        if (req.LocalSourcePath is not null) p.LocalSourcePath = req.LocalSourcePath.Trim();
        if (req.GitlabUsername is not null) p.GitlabUsername = req.GitlabUsername.Trim();
        if (!string.IsNullOrEmpty(req.GitlabPassword)) p.GitlabPasswordProtected = _secrets.Protect(req.GitlabPassword);
        if (req.TargetServer is not null) p.TargetServer = req.TargetServer.Trim();
        if (req.ServerMemory is not null) p.ServerMemory = req.ServerMemory.Trim();
        if (req.ServerRam is not null) p.ServerRam = req.ServerRam.Trim();
        if (req.ServerOs is not null) p.ServerOs = req.ServerOs.Trim();
        if (req.TestIin is not null) p.TestIin = req.TestIin.Trim();
        if (req.SshHost is not null) p.SshHost = req.SshHost.Trim();
        if (req.SshUsername is not null) p.SshUsername = req.SshUsername.Trim();
        if (!string.IsNullOrEmpty(req.SshPassword)) p.SshPasswordProtected = _secrets.Protect(req.SshPassword);
        _projects.Update(p);
        await _uow.SaveChangesAsync(ct);
        return _mapper.Map<ProjectDto>(p);
    }

    public async Task<ProjectDto> UpdateSshCommandsAsync(Guid id, SshCommandsRequest req, CancellationToken ct = default)
    {
        var p = await _projects.GetByIdAsync(id, ct) ?? throw new DomainException("проект не найден");
        p.SshLinuxCommand = string.IsNullOrWhiteSpace(req.LinuxCommand) || req.LinuxCommand.Trim() == SshMeasureCommands.Linux
            ? ""
            : req.LinuxCommand.Trim();
        p.SshWindowsCommand = string.IsNullOrWhiteSpace(req.WindowsCommand) || req.WindowsCommand.Trim() == SshMeasureCommands.Windows.Trim()
            ? ""
            : req.WindowsCommand.Trim();
        p.UpdatedAt = DateTime.UtcNow;
        _projects.Update(p);
        await _uow.SaveChangesAsync(ct);
        return _mapper.Map<ProjectDto>(p);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var p = await _projects.GetByIdAsync(id, ct) ?? throw new DomainException("проект не найден");
        _projects.Remove(p);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<GateConfigDto> GetGateAsync(Guid projectId, CancellationToken ct = default)
    {
        var p = await _projects.GetByIdAsync(projectId, ct) ?? throw new DomainException("проект не найден");
        return ToGateDto(p);
    }

    public async Task<GateConfigDto> UpsertGateAsync(Guid projectId, GateConfigRequest req, CancellationToken ct = default)
    {
        var p = await _projects.GetByIdAsync(projectId, ct) ?? throw new DomainException("проект не найден");
        var b = p.GateConfig;
        var cfg = b ?? QualityGateConfig.Defaults(projectId);
        cfg.PassThreshold = req.PassThreshold ?? cfg.PassThreshold;
        cfg.WarnThreshold = req.WarnThreshold ?? QualityGateConfig.DefaultWarnFor(cfg.PassThreshold);
        cfg.MinSecurityScore = req.MinSecurityScore ?? cfg.MinSecurityScore;
        cfg.SlaP95Ms = req.SlaP95Ms ?? cfg.SlaP95Ms;
        cfg.SlaP50Ms = req.SlaP50Ms ?? cfg.SlaP50Ms;
        cfg.TargetRps = req.TargetRps ?? cfg.TargetRps;
        req.Weights?.ApplyTo(cfg);
        cfg.UpdatedAt = DateTime.UtcNow;
        cfg.EnsureValid();
        if (b is null)
            p.GateConfig = cfg;
        await _uow.SaveChangesAsync(ct);
        return ToGateDto(p);
    }

    public async Task DeleteGateAsync(Guid projectId, CancellationToken ct = default)
    {
        var p = await _projects.GetByIdAsync(projectId, ct) ?? throw new DomainException("проект не найден");
        if (p.GateConfig is not null)
            _projects.RemoveGateConfig(p.GateConfig);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<ProjectQualitySummary> GetQualitySummaryAsync(Guid projectId, CancellationToken ct = default)
    {
        var p = await _projects.GetWithEndpointsAsync(projectId, ct)
                ?? throw new DomainException("проект не найден");
        var summaries = new List<EndpointScoreSummary>();
        var sec = 100d;
        double perf = 0, rel = 0, scal = 0, func = 0, secSum = 0, comp = 0, doc = 0, port = 0;
        foreach (var e in p.ApiEndpoints)
        {
            var latest = await _results.GetLatestAsync(e.Id, ct);
            if (latest is null) continue;
            summaries.Add(new EndpointScoreSummary(
                e.Id, e.Name, e.Method, e.Url, latest.OverallScore, latest.Status.ToString(), latest.Timestamp));
            sec = Math.Min(sec, (double)latest.SecurityScore);
            perf += (double)latest.PerformanceScore;
            rel += (double)latest.ReliabilityScore;
            scal += (double)latest.ScalabilityScore;
            func += (double)latest.FunctionalityScore;
            secSum += (double)latest.SecurityScore;
            comp += (double)latest.CompatibilityScore;
            doc += (double)latest.DocumentationScore;
            port += (double)latest.PortabilityScore;
        }

        var activeGate = p.GateConfig ?? QualityGateConfig.UnsavedFor(p.Environment);
        var recommended = activeGate.PassThreshold;
        if (summaries.Count == 0)
            return new ProjectQualitySummary(projectId, p.ApiEndpoints.Count, 0, 0, recommended, 0, 0, 0, 0, 0, "N/A", "N/A", summaries);

        var scores = summaries.Select(x => (double)x.Score).ToList();
        var avg = Math.Round(scores.Average(), 2);
        var gate = QualityScoreService.EvaluateGate(avg, sec, activeGate);
        var pass = summaries.Count(x => x.Gate == nameof(QualityStatus.PASS));
        var warn = summaries.Count(x => x.Gate == nameof(QualityStatus.WARN));
        var fail = summaries.Count(x => x.Gate == nameof(QualityStatus.FAIL));
        var n = summaries.Count;
        var averages = new SubScores(
            Math.Round(perf / n, 2), Math.Round(rel / n, 2), Math.Round(scal / n, 2), Math.Round(func / n, 2),
            Math.Round(secSum / n, 2), Math.Round(comp / n, 2), Math.Round(doc / n, 2), Math.Round(port / n, 2));
        var run = await _runs.GetLatestScoredAsync(projectId, ct);
        var runScores = run is null ? null : ParseScores(run.SubScoresJson);
        if (run?.Score is double runScore && runScores is not null)
        {
            var tested = CountEndpoints(run.EndpointsJson);
            return new ProjectQualitySummary(
                projectId, p.ApiEndpoints.Count, tested > 0 ? tested : summaries.Count,
                Math.Round(runScore, 2), recommended, scores.Min(), scores.Max(),
                pass, warn, fail, run.GateStatus ?? gate.Status.ToString(), run.Verdict ?? gate.Verdict,
                summaries, runScores, runScores.Security);
        }
        return new ProjectQualitySummary(
            projectId, p.ApiEndpoints.Count, summaries.Count,
            avg, recommended, scores.Min(), scores.Max(),
            pass, warn, fail, gate.Status.ToString(), gate.Verdict, summaries, averages, Math.Round(sec, 2));
    }

    private static SubScores? ParseScores(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<SubScores>(json, Json);

    private static int CountEndpoints(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return 0;
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.GetArrayLength() : 0;
    }

    private static GateConfigDto ToGateDto(Project p)
    {
        var c = p.GateConfig ?? QualityGateConfig.UnsavedFor(p.Environment);
        var isDefault = p.GateConfig is null;
        return new GateConfigDto(p.Id, c.PassThreshold, c.WarnThreshold, c.MinSecurityScore,
            c.SlaP95Ms, c.SlaP50Ms, c.TargetRps, isDefault, isDefault ? null : c.UpdatedAt,
            isDefault ? ScoreWeightsDto.Defaults : ScoreWeightsDto.From(c));
    }
}
