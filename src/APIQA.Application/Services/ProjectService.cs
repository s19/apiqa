using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using APIQA.Domain.Enums;
using APIQA.Domain.Exceptions;
using AutoMapper;

namespace APIQA.Application.Services;

public class ProjectService
{
    private readonly IProjectRepository _projects;
    private readonly IApiEndpointRepository _endpoints;
    private readonly IQualityResultRepository _results;
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ISecretProtector _secrets;

    public ProjectService(
        IProjectRepository projects,
        IApiEndpointRepository endpoints,
        IQualityResultRepository results,
        IUnitOfWork uow,
        IMapper mapper,
        ISecretProtector secrets)
    {
        _projects = projects;
        _endpoints = endpoints;
        _results = results;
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
        if (req.OpenApiUrl is not null) p.OpenApiUrl = req.OpenApiUrl;
        if (req.SourceLocation is not null) p.SourceLocation = req.SourceLocation;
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
        return ToGateDto(projectId, p.GateConfig);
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
        return ToGateDto(projectId, cfg);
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
        foreach (var e in p.ApiEndpoints)
        {
            var latest = await _results.GetLatestAsync(e.Id, ct);
            if (latest is null) continue;
            summaries.Add(new EndpointScoreSummary(
                e.Id, e.Name, e.Method, e.Url, latest.OverallScore, latest.Status.ToString(), latest.Timestamp));
            sec = Math.Min(sec, (double)latest.SecurityScore);
        }

        var recommended = p.GateConfig?.PassThreshold ?? QualityGateConfig.DefaultPass;
        if (summaries.Count == 0)
            return new ProjectQualitySummary(projectId, p.ApiEndpoints.Count, 0, 0, recommended, 0, 0, 0, 0, 0, "N/A", "N/A", summaries);

        var scores = summaries.Select(x => (double)x.Score).ToList();
        var avg = Math.Round(scores.Average(), 2);
        var gate = QualityScoreService.EvaluateGate(avg, sec, p.GateConfig);
        var pass = summaries.Count(x => x.Gate == nameof(QualityStatus.PASS));
        var warn = summaries.Count(x => x.Gate == nameof(QualityStatus.WARN));
        var fail = summaries.Count(x => x.Gate == nameof(QualityStatus.FAIL));
        return new ProjectQualitySummary(
            projectId, p.ApiEndpoints.Count, summaries.Count,
            avg, recommended, scores.Min(), scores.Max(),
            pass, warn, fail, gate.Status.ToString(), gate.Verdict, summaries);
    }

    private static GateConfigDto ToGateDto(Guid projectId, QualityGateConfig? c) =>
        c is null
            ? new GateConfigDto(projectId, QualityGateConfig.DefaultPass, QualityGateConfig.DefaultWarn,
                QualityGateConfig.DefaultMinSec, QualityGateConfig.DefaultSlaP95Ms,
                QualityGateConfig.DefaultSlaP50Ms, QualityGateConfig.DefaultTargetRps, true, null,
                ScoreWeightsDto.Defaults)
            : new GateConfigDto(projectId, c.PassThreshold, c.WarnThreshold, c.MinSecurityScore,
                c.SlaP95Ms, c.SlaP50Ms, c.TargetRps, false, c.UpdatedAt, ScoreWeightsDto.From(c));
}
